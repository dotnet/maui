using System;
using System.Collections;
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
using MotionEvent = Android.Views.MotionEvent;
using MotionEventActions = Android.Views.MotionEventActions;
using ScrollView = Microsoft.Maui.Controls.ScrollView;
using System.ComponentModel;
using Button = Microsoft.Maui.Controls.Button;
using ViewConfiguration = Android.Views.ViewConfiguration;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CollectionViewTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task KeepScrollOffsetWhenLoadingFooterIsAddedAndRemoved()
		{
			SetupBuilder();

			var items = new ObservableCollection<int>(Enumerable.Range(0, 40));
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				HeightRequest = 300,
				VerticalOptions = LayoutOptions.Start,
				ItemTemplate = new DataTemplate(() => new Grid { HeightRequest = 50 }),
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				var layout = Assert.IsAssignableFrom<LinearLayoutManager>(recyclerView.GetLayoutManager());
				var adapter = recyclerView.GetAdapter();
				const int anchor = 22;
				await AssertEventually(() => layout.ChildCount > 0);
				layout.ScrollToPositionWithOffset(anchor, -10);
				await AssertEventually(() => layout.FindFirstVisibleItemPosition() == anchor);
				var offset = recyclerView.ComputeVerticalScrollOffset();

				collectionView.Footer = new Label { Text = "Loading", HeightRequest = 50 };
				await AssertEventually(() => !recyclerView.HasPendingAdapterUpdates);
				Assert.Same(adapter, recyclerView.GetAdapter());
				Assert.Equal(items.Count + 1, adapter.ItemCount);
				Assert.Equal(offset, recyclerView.ComputeVerticalScrollOffset());

				for (int i = 0; i < 20; i++)
					items.Add(items.Count);
				collectionView.Footer = null;
				await AssertEventually(() => !recyclerView.HasPendingAdapterUpdates);

				Assert.Same(adapter, recyclerView.GetAdapter());
				Assert.Equal(items.Count, adapter.ItemCount);
				Assert.Equal(anchor, layout.FindFirstVisibleItemPosition());
				Assert.Equal(offset, recyclerView.ComputeVerticalScrollOffset());
			});
		}

		[Fact]
		public async Task ClearingFooterAfterUnpublishedListAppendRebuildsAdapter()
		{
			SetupBuilder();

			var items = Enumerable.Range(0, 40).ToList();
			var collectionView = new CollectionView
			{
				Footer = "Loading",
				ItemsSource = items,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
			{
				var recyclerView = handler.PlatformView;
				var adapter = recyclerView.GetAdapter();
				Assert.True(ItemViewType.IsFooter(adapter.GetItemViewType(40)));

				using var removals = new RemovalObserver();
				adapter.RegisterAdapterDataObserver(removals);
				try
				{
					items.Add(40);
					collectionView.Footer = null;

					Assert.Empty(removals.Removals);
					var updatedAdapter = recyclerView.GetAdapter();
					Assert.NotSame(adapter, updatedAdapter);
					Assert.Equal(41, updatedAdapter.ItemCount);
					Assert.False(ItemViewType.IsFooter(updatedAdapter.GetItemViewType(40)));
				}
				finally
				{
					if (ReferenceEquals(adapter, recyclerView.GetAdapter()))
						adapter.UnregisterAdapterDataObserver(removals);
				}
			});
		}

		[Fact]
		public async Task ClearingFooterBeforeObservableEnumerableAppendIsPublishedRebuildsAdapter()
		{
			SetupBuilder();

			var items = new ObservableCollection<int>(Enumerable.Range(0, 40));
			var collectionView = new CollectionView
			{
				Footer = new Label { Text = "Loading" },
				ItemsSource = new ObservableEnumerable(items),
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset
			};
			items.CollectionChanged += (_, _) => collectionView.Footer = null;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
			{
				var recyclerView = handler.PlatformView;
				var adapter = recyclerView.GetAdapter();
				Assert.Equal(41, adapter.ItemCount);
				Assert.True(ItemViewType.IsFooter(adapter.GetItemViewType(40)));

				using var removals = new RemovalObserver();
				adapter.RegisterAdapterDataObserver(removals);
				try
				{
					items.Add(40);

					Assert.Empty(removals.Removals);
					Assert.Null(collectionView.Footer);
					var updatedAdapter = recyclerView.GetAdapter();
					Assert.NotSame(adapter, updatedAdapter);
					Assert.Equal(41, updatedAdapter.ItemCount);
					Assert.False(ItemViewType.IsFooter(updatedAdapter.GetItemViewType(40)));
				}
				finally
				{
					// A rebuild disposes the old adapter and its observers.
					if (ReferenceEquals(adapter, recyclerView.GetAdapter()))
						adapter.UnregisterAdapterDataObserver(removals);
				}
			});
		}

		[Fact]
		public async Task LoadingFooterHolderRecyclesItsContentAndBindsReplacement()
		{
			SetupBuilder();

			var items = new ObservableCollection<int>(Enumerable.Range(0, 40));
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
			{
				var recyclerView = handler.PlatformView;
				var adapter = recyclerView.GetAdapter();
				var footer = new Label { Text = "Loading" };
				collectionView.Footer = footer;
				var position = items.Count;
				var holder = Assert.IsAssignableFrom<RecyclerView.ViewHolder>(
					adapter.CreateViewHolder(recyclerView, adapter.GetItemViewType(position)));
				adapter.BindViewHolder(holder, position);
				var footerHandler = Assert.IsAssignableFrom<IPlatformViewHandler>(footer.Handler);
				var platformFooter = Assert.IsAssignableFrom<AView>(footerHandler.ContainerView ?? footerHandler.PlatformView);
				var viewHost = Assert.IsType<ItemContentView>(platformFooter.Parent);
				Assert.Same(footer, viewHost.View);

				collectionView.Footer = null;
				adapter.OnViewRecycled(holder);
				Assert.Null(viewHost.View);
				Assert.Null(platformFooter.Parent);

				var pool = recyclerView.GetRecycledViewPool();
				pool.PutRecycledView(holder);
				Assert.Same(holder, pool.GetRecycledView(holder.ItemViewType));

				collectionView.Footer = "Loading more";
				Assert.Same(adapter, recyclerView.GetAdapter());
				adapter.BindViewHolder(holder, position);
				var host = Assert.IsAssignableFrom<global::Android.Views.ViewGroup>(holder.ItemView);
				Assert.Equal("Loading more", Assert.IsType<TextView>(host.GetChildAt(0)).Text);
				adapter.OnViewRecycled(holder);
			});
		}

		[Fact]
		public async Task AddingPlainFooterDoesNotReuseRetiredTemplateHolder()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = new ObservableCollection<int> { 0 },
				FooterTemplate = new DataTemplate(() => new Label { Text = "Templated footer" }),
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
			{
				var recyclerView = handler.PlatformView;
				var adapter = recyclerView.GetAdapter();
				var position = adapter.ItemCount - 1;
				var templateType = adapter.GetItemViewType(position);
				var templateHolder = Assert.IsType<TemplatedItemViewHolder>(adapter.CreateViewHolder(recyclerView, templateType));
				adapter.BindViewHolder(templateHolder, position);
				Assert.NotNull(templateHolder.View.Handler);

				collectionView.FooterTemplate = null;
				Assert.Same(adapter, recyclerView.GetAdapter());
				Assert.Equal(position, adapter.ItemCount);

				adapter.OnViewRecycled(templateHolder);
				var pool = recyclerView.GetRecycledViewPool();
				pool.PutRecycledView(templateHolder);
				Assert.True(pool.GetRecycledViewCount(templateType) > 0);

				var footer = new Label { Text = "Plain footer" };
				collectionView.Footer = footer;
				Assert.Same(adapter, recyclerView.GetAdapter());
				var footerType = adapter.GetItemViewType(position);
				var holder = Assert.IsAssignableFrom<RecyclerView.ViewHolder>(
					pool.GetRecycledView(footerType) ?? adapter.CreateViewHolder(recyclerView, footerType));
				try
				{
					adapter.BindViewHolder(holder, position);
					Assert.Same(collectionView, footer.Parent);
					var nativeFooter = Assert.IsAssignableFrom<TextView>(footer.Handler.PlatformView);
					Assert.Equal("Plain footer", nativeFooter.Text);
				}
				finally
				{
					adapter.OnViewRecycled(holder);
				}
			});
		}

		[Fact]
		public async Task DisconnectHandlersDisconnectsAssignedRecycledFooter()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var child = new Label { Text = "Loading" };
				var footer = new Grid { child };
				var collectionView = new CollectionView { ItemsSource = new[] { 0 }, Footer = footer };
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recyclerView = handler.PlatformView;
				var adapter = recyclerView.GetAdapter();
				var position = adapter.ItemCount - 1;
				var viewType = adapter.GetItemViewType(position);
				Assert.True(ItemViewType.IsFooter(viewType));
				using var holder = Assert.IsAssignableFrom<RecyclerView.ViewHolder>(
					adapter.CreateViewHolder(recyclerView, viewType));
				adapter.BindViewHolder(holder, position);
				Assert.Same(collectionView, footer.Parent);

				adapter.OnViewRecycled(holder);
				Assert.Same(footer, collectionView.Footer);
				Assert.Null(footer.Parent);
				Assert.NotNull(footer.Handler);
				Assert.NotNull(child.Handler);

				collectionView.DisconnectHandlers();

				Assert.Null(footer.Handler);
				Assert.Null(child.Handler);
			});
		}

		[Fact]
		public async Task DisconnectHandlersDisconnectsFormerRecycledFootersUnlessReparented()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView
				{
					ItemsSource = new[] { 0 },
					ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset
				};
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recyclerView = handler.PlatformView;
				var adapter = recyclerView.GetAdapter();

				var firstChild = new Label();
				var firstFooter = new Grid { firstChild };
				using (var holder = BindFooter(firstFooter))
					adapter.OnViewRecycled(holder);
				collectionView.Footer = null;

				var secondChild = new Label();
				var secondFooter = new Grid { secondChild };
				using (var holder = BindFooter(secondFooter))
				{
					collectionView.Footer = null;
					adapter.OnViewRecycled(holder);
				}

				var adoptedFooter = new Label();
				using (var holder = BindFooter(adoptedFooter))
					adapter.OnViewRecycled(holder);
				collectionView.Footer = null;
				var newParent = new Grid { adoptedFooter };
				var adoptedHandler = Assert.IsAssignableFrom<IElementHandler>(adoptedFooter.Handler);

				Assert.Null(firstFooter.Parent);
				Assert.Null(secondFooter.Parent);
				Assert.NotNull(firstFooter.Handler);
				Assert.NotNull(firstChild.Handler);
				Assert.NotNull(secondFooter.Handler);
				Assert.NotNull(secondChild.Handler);

				collectionView.DisconnectHandlers();

				Assert.Null(firstFooter.Handler);
				Assert.Null(firstChild.Handler);
				Assert.Null(secondFooter.Handler);
				Assert.Null(secondChild.Handler);
				Assert.Same(newParent, adoptedFooter.Parent);
				Assert.Same(adoptedHandler, adoptedFooter.Handler);
				newParent.DisconnectHandlers();

				RecyclerView.ViewHolder BindFooter(View footer)
				{
					collectionView.Footer = footer;
					Assert.Same(adapter, recyclerView.GetAdapter());
					var position = adapter.ItemCount - 1;
					var viewType = adapter.GetItemViewType(position);
					Assert.True(ItemViewType.IsFooter(viewType));
					var holder = Assert.IsAssignableFrom<RecyclerView.ViewHolder>(
						adapter.CreateViewHolder(recyclerView, viewType));
					adapter.BindViewHolder(holder, position);
					Assert.Same(collectionView, footer.Parent);
					return holder;
				}
			});
		}

		sealed class ObservableEnumerable(ObservableCollection<int> items) : IEnumerable, INotifyCollectionChanged
		{
			public event NotifyCollectionChangedEventHandler CollectionChanged
			{
				add => items.CollectionChanged += value;
				remove => items.CollectionChanged -= value;
			}

			public IEnumerator GetEnumerator() => items.GetEnumerator();
		}

		[Fact]
		public async Task RepeatedVisibilityDoesNotAwakenScrollBars()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, ScrollBarTestCollectionViewHandler>();
			}));

			var collectionView = new CollectionView
			{
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal),
				HorizontalScrollBarVisibility = ScrollBarVisibility.Always,
				ItemTemplate = new DataTemplate(() => new Grid { WidthRequest = 100, HeightRequest = 50 }),
				ItemsSource = Enumerable.Range(0, 20).ToArray()
			};

			await CreateHandlerAndAddToWindow<ScrollBarTestCollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = Assert.IsType<ScrollBarTestRecyclerView>(handler.PlatformView);
				await AssertEventually(() => recyclerView.IsAttachedToWindow && recyclerView.CanScrollHorizontally(1));
				recyclerView.ScrollbarFadingEnabled = true;

				// Exercise the same native callback as a RecyclerView reattachment, without
				// depending on the Android version's implementation of attachViewToParent.
				recyclerView.OnVisibilityAggregated(false);
				recyclerView.LastScrollbarWake = null;
				recyclerView.OnVisibilityAggregated(true);
				Assert.True(recyclerView.LastScrollbarWake);

				recyclerView.LastScrollbarWake = null;
				recyclerView.OnVisibilityAggregated(true);
				Assert.False(recyclerView.LastScrollbarWake);

				recyclerView.LastScrollbarWake = null;
				int offset = recyclerView.ComputeHorizontalScrollOffset();
				recyclerView.ScrollBy(20, 0);
				Assert.True(recyclerView.ComputeHorizontalScrollOffset() > offset);
				Assert.True(recyclerView.LastScrollbarWake);
			});
		}

		class ScrollBarTestCollectionViewHandler : CollectionViewHandler
		{
			protected override RecyclerView CreatePlatformView() => new ScrollBarTestRecyclerView(Context, GetItemsLayout, CreateAdapter);
		}

		class ScrollBarTestRecyclerView(Context context,
			System.Func<IItemsLayout> getItemsLayout, System.Func<GroupableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>> createAdapter)
			: MauiRecyclerView<ReorderableItemsView, GroupableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>, IGroupableItemsViewSource>(context, getItemsLayout, createAdapter)
		{
			public bool? LastScrollbarWake { get; set; }

			protected override bool AwakenScrollBars(int startDelay, bool invalidate)
			{
				var awakened = base.AwakenScrollBars(startDelay, invalidate);
				LastScrollbarWake = awakened;
				return awakened;
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DisconnectingOwnerDuringBindRemovesUnwrappedNativeContent(bool rebind)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView();
				var ownerHandler = CreateHandler<CollectionViewHandler>(collectionView);
				var root = new Grid { Shadow = new Shadow { Brush = Brush.Black } };
				using var content = new ItemContentView(ownerHandler.PlatformView.Context);
				using var holder = new TemplatedItemViewHolder(content, new DataTemplate(() => root));
				AView underlying = null;

				void DisconnectOwner()
				{
					var handler = Assert.IsAssignableFrom<IPlatformViewHandler>(root.Handler);
					var wrapper = Assert.IsType<WrapperView>(handler.ContainerView);
					underlying = handler.PlatformView;
					Assert.Same(content, wrapper.Parent);
					Assert.Same(wrapper, underlying.Parent);
					((IElementHandler)ownerHandler).DisconnectHandler();
					Assert.Same(content, underlying.Parent);
				}

				if (rebind)
				{
					holder.Bind("First", collectionView);
					holder.Recycle(collectionView);
					root.BindingContextChanged += (_, _) => DisconnectOwner();
				}
				else
				{
					collectionView.ChildAdded += (_, args) =>
					{
						if (ReferenceEquals(args.Element, root))
							DisconnectOwner();
					};
				}

				holder.Bind("Next", collectionView);

				Assert.NotNull(underlying);
				Assert.Null(underlying.Parent);
				Assert.Equal(0, content.ChildCount);
				Assert.Null(holder.View);
				Assert.Null(root.Handler);
			});
		}

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		[InlineData(true, false)]
		public async Task DisconnectingOwnerDuringFirstBindAbandonsCell(bool adoptTemplate, bool duringRealization)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView();
				var ownerHandler = CreateHandler<CollectionViewHandler>(collectionView);
				var child = new Label { Text = "Item" };
				var root = new Grid { child };
				var destination = adoptTemplate ? new Grid() : null;
				var destinationHandler = destination is not null ? CreateHandler<LayoutHandler>(destination) : null;
				using var content = new ItemContentView(ownerHandler.PlatformView.Context);
				using var holder = new TemplatedItemViewHolder(content, new DataTemplate(() => root));
				IElementHandler rootHandler = null;
				IElementHandler childHandler = null;
				void DisconnectOwner()
				{
					if (child.Handler is null || childHandler is not null)
						return;

					rootHandler = root.Handler;
					childHandler = child.Handler;
					if (destination is not null)
					{
						if (!duringRealization)
						{
							collectionView.RemoveLogicalChild(root);
							content.RemoveView(root.ToPlatform(MauiContext));
						}
						destination.Add(root);
					}
					((IElementHandler)ownerHandler).DisconnectHandler();
				}

				if (duringRealization)
					child.HandlerChanged += (_, _) => DisconnectOwner();
				else
					collectionView.ChildAdded += (_, args) =>
					{
						if (ReferenceEquals(args.Element, root))
							DisconnectOwner();
					};

				holder.Bind("Item", collectionView);

				Assert.NotNull(rootHandler);
				Assert.NotNull(childHandler);
				Assert.Null(collectionView.Handler);
				Assert.Null(holder.View);
				Assert.Equal(0, content.ChildCount);
				Assert.Same(destination, root.Parent);
				if (adoptTemplate)
				{
					Assert.Same(rootHandler, root.Handler);
					Assert.Same(childHandler, child.Handler);
					Assert.Same(destinationHandler.PlatformView, root.ToPlatform(MauiContext).Parent);
					destination.DisconnectHandlers();
				}
				else
				{
					Assert.Null(root.Handler);
					Assert.Null(child.Handler);
				}
			});
		}

		[Theory]
		[InlineData(0, SelectionMode.Single, 1)]
		[InlineData(1, SelectionMode.Single, 1)]
		[InlineData(2, SelectionMode.Single, 1)]
		[InlineData(1, SelectionMode.Multiple, 1)]
		[InlineData(2, SelectionMode.Multiple, 1)]
		[InlineData(1, SelectionMode.None, 1)]
		[InlineData(2, SelectionMode.None, 1)]
		[InlineData(1, SelectionMode.Multiple, 2)]
		[InlineData(2, SelectionMode.Multiple, 2)]
		[InlineData(1, SelectionMode.Multiple, 2, "DragOut")]
		[InlineData(2, SelectionMode.Multiple, 2, "DragBack")]
		[InlineData(2, SelectionMode.Multiple, 2, "ReleaseOutside")]
		[InlineData(1, SelectionMode.Multiple, 1, "FirstReleaseOutside")]
		[InlineData(2, SelectionMode.Multiple, 2, "LongPress")]
		[InlineData(1, SelectionMode.Multiple, 1, "", true)]
		[InlineData(1, SelectionMode.Multiple, 2, "", true)]
		public async Task TemplateRootTapPreservesSelection(int requiredTaps, SelectionMode selectionMode, int tapCount, string pressScenario = "", bool disconnectOnSelection = false)
		{
			SetupBuilder();

			var item = new object();
			int selectionChanges = 0;
			int taps = 0;
			int tapsAtDisconnect = -1;
			int longPresses = 0;
			var items = pressScenario.Length == 0 ? new[] { item } : Enumerable.Range(0, 100).Select(_ => new object()).Prepend(item).ToArray();
			var collectionView = new CollectionView
			{
				SelectionMode = selectionMode,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() =>
				{
					var root = new Grid { HeightRequest = 70 };
					root.Add(new Label { Text = "Item" });
					VisualStateManager.SetVisualStateGroups(root, new VisualStateGroupList
					{
						new VisualStateGroup
						{
							Name = "CommonStates",
							States =
							{
								new VisualState
								{
									Name = "Normal",
									Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Red } }
								},
								new VisualState
								{
									Name = "Selected",
									Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Green } }
								}
							}
						}
					});
					if (requiredTaps > 0)
					{
						var gesture = new TapGestureRecognizer { NumberOfTapsRequired = requiredTaps };
						gesture.Tapped += (_, _) => taps++;
						root.GestureRecognizers.Add(gesture);
					}
					if (pressScenario == "LongPress")
					{
						var gesture = new LongPressGestureRecognizer();
						gesture.LongPressed += (_, _) => longPresses++;
						root.GestureRecognizers.Add(gesture);
					}
					return root;
				})
			};
			collectionView.SelectionChanged += (_, _) =>
			{
				selectionChanges++;
				if (disconnectOnSelection && selectionChanges == tapCount)
				{
					tapsAtDisconnect = taps;
					collectionView.DisconnectHandlers();
				}
			};
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);
				var recyclerView = handler.PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(recyclerView.FindViewHolderForAdapterPosition(0));
				var root = holder.View;
				float x = holder.ItemView.Left + holder.ItemView.Width / 2f;
				float y = holder.ItemView.Top + holder.ItemView.Height / 2f;
				float outsideX = holder.ItemView.Right + 1;
				if (pressScenario.Length != 0)
				{
					Assert.True(recyclerView.CanScrollVertically(1));
					Assert.False(recyclerView.CanScrollHorizontally(1));
					if (pressScenario is "ReleaseOutside" or "FirstReleaseOutside")
						x = holder.ItemView.Right - 1;
				}

				long downTime = global::Android.OS.SystemClock.UptimeMillis();
				for (int i = 0; i < tapCount; i++)
				{
					long tapTime = downTime + i * 100;
					bool isSecondPress = i == 1;
					float releaseX = pressScenario == "FirstReleaseOutside" ||
						(isSecondPress && pressScenario is ("DragOut" or "ReleaseOutside")) ? outsideX : x;
					using var down = MotionEvent.Obtain(tapTime, tapTime, MotionEventActions.Down, x, y, 0);
					recyclerView.DispatchTouchEvent(down);
					if (isSecondPress && pressScenario is ("DragOut" or "DragBack"))
					{
						using var move = MotionEvent.Obtain(tapTime, tapTime + 25, MotionEventActions.Move, outsideX, y, 0);
						recyclerView.DispatchTouchEvent(move);
					}
					long releaseTime = tapTime + 50;
					if (isSecondPress && pressScenario == "LongPress")
					{
						await AssertEventually(() => longPresses == 1, timeout: ViewConfiguration.LongPressTimeout + 1500);
						releaseTime = global::Android.OS.SystemClock.UptimeMillis();
					}
					using var up = MotionEvent.Obtain(tapTime, releaseTime, MotionEventActions.Up, releaseX, y, 0);
					recyclerView.DispatchTouchEvent(up);
				}

				int expectedChanges = selectionMode == SelectionMode.None || pressScenario == "FirstReleaseOutside"
					? 0 : pressScenario.Length != 0 ? 1 : tapCount;
				if (expectedChanges > 0)
					await AssertEventually(() => selectionChanges >= expectedChanges);

				Assert.Equal(expectedChanges, selectionChanges);
				Assert.Equal(requiredTaps == 1 ? tapCount : requiredTaps == 2 && tapCount == 2 ? 1 : 0, taps);
				if (disconnectOnSelection)
				{
					Assert.Equal(tapCount - 1, tapsAtDisconnect);
					Assert.Null(collectionView.Handler);
					Assert.Null(root.Handler);
					return;
				}

				Assert.Equal(selectionMode == SelectionMode.Single ? item : null, collectionView.SelectedItem);
				if (selectionMode == SelectionMode.Multiple && expectedChanges == 1)
					Assert.Same(item, Assert.Single(collectionView.SelectedItems));
				else
					Assert.Empty(collectionView.SelectedItems);
				bool isSelected = expectedChanges == 1;
				Assert.Equal(isSelected, holder.View.IsItemSelected);
				Assert.Equal(isSelected ? Colors.Green : Colors.Red, holder.View.BackgroundColor);
			});
		}

		[Theory]
		[InlineData(SelectionMode.Single, false)]
		[InlineData(SelectionMode.Single, true)]
		[InlineData(SelectionMode.Multiple, false)]
		[InlineData(SelectionMode.Multiple, true)]
		public Task BindSelectionUsesCustomPositionMapping(SelectionMode mode, bool overrideAdapterPosition)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var rows = new[] { new SelectionRow(1), new SelectionRow(2) };
				var collectionView = CreatePreselectedCollectionView(mode, rows, new SelectionRow(2));
				using var adapter = new StableIdSelectionAdapter(collectionView, overrideAdapterPosition);
				using var textView = new TextView(MauiContext.Context);
				using var holder = new TextViewHolder(textView);

				// The source maps by ID, while the adapter override can deliberately remap that ID.
				int selectedPosition = overrideAdapterPosition ? 0 : 1;
				adapter.OnBindViewHolder(holder, selectedPosition);
				Assert.True(holder.IsSelected);
				adapter.OnViewRecycled(holder);
				adapter.OnBindViewHolder(holder, 1 - selectedPosition);
				Assert.False(holder.IsSelected);
				adapter.OnViewRecycled(holder);
				Assert.Equal(2, adapter.ItemReads);
			});
		}

		[Theory]
		[InlineData(SelectionMode.Single)]
		[InlineData(SelectionMode.Multiple)]
		public Task BindSelectionOnlySelectsFirstEqualItem(SelectionMode mode)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var rows = new[] { new EqualSelectionRow(1), new EqualSelectionRow(1) };
				var collectionView = CreatePreselectedCollectionView(mode, rows, new EqualSelectionRow(1));
				using var adapter = new SelectableItemsViewAdapter<CollectionView, IItemsViewSource>(collectionView);
				using var textView = new TextView(MauiContext.Context);
				using var holder = new TextViewHolder(textView);

				adapter.OnBindViewHolder(holder, 1);
				Assert.False(holder.IsSelected);
				adapter.OnViewRecycled(holder);
				adapter.OnBindViewHolder(holder, 0);
				Assert.True(holder.IsSelected);
				adapter.OnViewRecycled(holder);
				adapter.OnBindViewHolder(holder, 1);
				Assert.False(holder.IsSelected);
				adapter.OnViewRecycled(holder);
			});
		}

		[Theory]
		[InlineData(SelectionMode.Single)]
		[InlineData(SelectionMode.Multiple)]
		public Task CheckingSelectedPositionDoesNotAllocate(SelectionMode mode)
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var rows = new[] { new SelectionRow(1), new SelectionRow(2) };
				var collectionView = CreatePreselectedCollectionView(mode, rows, rows[0]);
				using var adapter = new StableIdSelectionAdapter(collectionView, overrideAdapterPosition: false);
				const int iterations = 128;
				for (int i = 0; i < iterations; i++)
					adapter.PositionIsSelected(i & 1);

				int lookupsBefore = adapter.PositionLookupCalls;
				int selectedCount = 0;
				long before = System.GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < iterations; i++)
					if (adapter.PositionIsSelected(i & 1))
						selectedCount++;
				long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

				Assert.Equal(iterations / 2, selectedCount);
				Assert.Equal(iterations, adapter.PositionLookupCalls - lookupsBefore);
				Assert.True(allocated < iterations * 16, $"Selection checks allocated {allocated} bytes.");
			});
		}

		static CollectionView CreatePreselectedCollectionView(SelectionMode mode, object[] rows, object selection)
		{
			var collectionView = new CollectionView { ItemsSource = rows, SelectionMode = mode };
			if (mode == SelectionMode.Single)
				collectionView.SelectedItem = selection;
			else
				collectionView.SelectedItems.Add(selection);
			return collectionView;
		}

		sealed class SelectionRow(int id)
		{
			public int Id { get; } = id;
		}

		sealed record EqualSelectionRow(int Id);

		sealed class StableIdSelectionAdapter(CollectionView view, bool overrideAdapterPosition)
			: SelectableItemsViewAdapter<CollectionView, IItemsViewSource>(view)
		{
			public int ItemReads => ((StableIdItemsSource)ItemsSource).ItemReads;
			public int PositionLookupCalls { get; private set; }

			protected override IItemsViewSource CreateItemsSource() => new StableIdItemsSource((SelectionRow[])ItemsView.ItemsSource);

			public override int GetPositionForItem(object item)
			{
				PositionLookupCalls++;
				return overrideAdapterPosition && item is SelectionRow { Id: 2 } ? 0 : base.GetPositionForItem(item);
			}
		}

		sealed class StableIdItemsSource(SelectionRow[] rows) : IItemsViewSource
		{
			public int ItemReads { get; private set; }
			public int Count => rows.Length;
			public bool HasHeader { get; set; }
			public bool HasFooter { get; set; }
			public bool IsHeader(int position) => false;
			public bool IsFooter(int position) => false;
			public void Dispose() { }

			public object GetItem(int position)
			{
				ItemReads++;
				return rows[position];
			}

			public int GetPosition(object item)
			{
				for (int i = 0; i < rows.Length; i++)
					if (item is SelectionRow row && rows[i].Id == row.Id)
						return i;
				return -1;
			}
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

				if (orientation == ItemsLayoutOrientation.Vertical)
				{
					collectionView.FlowDirection = FlowDirection.RightToLeft;
					MeasureAndLayout();
					AssertChildBounds(expectedSpacing);

					collectionView.FlowDirection = FlowDirection.LeftToRight;
					MeasureAndLayout();
					AssertChildBounds(expectedSpacing);
				}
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

		[Theory]
		[InlineData(false, 0)]
		[InlineData(false, 1)]
		[InlineData(false, 2)]
		[InlineData(false, 3)]
		[InlineData(false, 4)]
		[InlineData(true, 0)]
		[InlineData(true, 1)]
		[InlineData(true, 2)]
		[InlineData(true, 3)]
		[InlineData(true, 4)]
		public async Task HorizontalEmptyViewFitsBetweenHeaderAndFooter(bool gridLayout, int contentKind)
		{
			SetupBuilder();

			double spacing = contentKind == 4 ? 0.1 : 12;
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = CreateEmptyViewTestLayout(gridLayout, ItemsLayoutOrientation.Horizontal, spacing),
				EmptyView = new Grid
				{
					BackgroundColor = Colors.LightGray,
					Children = { new Label { Text = new string('W', 80) } }
				}
			};

			if (contentKind == 0 || contentKind == 4)
			{
				collectionView.Header = new Grid { WidthRequest = contentKind == 4 ? 0 : 45, HeightRequest = 35 };
				collectionView.Footer = new Grid { WidthRequest = 65, HeightRequest = 50 };
			}
			else if (contentKind == 2)
			{
				collectionView.Header = "Header";
				collectionView.Footer = "Footer";
			}
			else
			{
				collectionView.Header = contentKind == 1 ? 45d : new HeaderFooterWidth(45);
				collectionView.Footer = contentKind == 1 ? 65d : new HeaderFooterWidth(65);
				collectionView.HeaderTemplate = contentKind == 1 ? CreateWidthRequestTemplate() : new WidthRequestTemplateSelector();
				collectionView.FooterTemplate = contentKind == 1 ? CreateWidthRequestTemplate() : new WidthRequestTemplateSelector();
			}

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertHorizontalEmptyViewLayout(recyclerView, true, true, spacing);

				if (contentKind != 2)
				{
					var header = recyclerView.FindViewHolderForAdapterPosition(0).ItemView;
					var footer = recyclerView.FindViewHolderForAdapterPosition(2).ItemView;
					Assert.InRange(Math.Abs(header.Width - (int)recyclerView.Context.ToPixels(contentKind == 4 ? 0 : 45)), 0, 2);
					Assert.InRange(Math.Abs(footer.Width - (int)recyclerView.Context.ToPixels(65)), 0, 2);
				}

				if (contentKind == 1 || contentKind == 3)
				{
					if (collectionView.Footer is HeaderFooterWidth footerWidth)
					{
						footerWidth.SetWidth(80);
						await AssertEventually(() =>
							recyclerView.FindViewHolderForAdapterPosition(2)?.ItemView.Width == (int)recyclerView.Context.ToPixels(80));
						await AssertHorizontalEmptyViewLayout(recyclerView, true, true, spacing);
					}

					collectionView.Footer = contentKind == 1 ? 95d : new HeaderFooterWidth(95);
					await AssertEventually(() =>
						recyclerView.FindViewHolderForAdapterPosition(2)?.ItemView.Width == (int)recyclerView.Context.ToPixels(95));
					await AssertHorizontalEmptyViewLayout(recyclerView, true, true, spacing);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HorizontalEmptyViewClampsWidthWhenMeasuredSidesExceedViewport(bool gridLayout)
		{
			SetupBuilder();
			var header = new Grid { WidthRequest = 45, HeightRequest = 35 };
			var footer = new Grid { WidthRequest = 65, HeightRequest = 50 };
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = CreateEmptyViewTestLayout(gridLayout, ItemsLayoutOrientation.Horizontal, 0),
				Header = header,
				Footer = footer,
				EmptyView = new Grid()
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 0);
				var headerView = recyclerView.FindViewHolderForAdapterPosition(0).ItemView;
				var emptyView = recyclerView.FindViewHolderForAdapterPosition(1).ItemView;
				var footerView = recyclerView.FindViewHolderForAdapterPosition(2).ItemView;

				// Keep both holders attached while measuring: an overflowing footer can move offscreen.
				recyclerView.SuppressLayout(true);
				try
				{
					void ResizeAndMeasure(Grid side, AView nativeSide, double width)
					{
						side.WidthRequest = width;
						nativeSide.ForceLayout();
						nativeSide.Measure(0, 0);
						Assert.Equal((int)recyclerView.Context.ToPixels(width), nativeSide.MeasuredWidth);
					}

					int MeasureEmptyWidth()
					{
						emptyView.ForceLayout();
						emptyView.Measure(0, 0);
						return emptyView.MeasuredWidth;
					}

					ResizeAndMeasure(header, headerView, 200);
					ResizeAndMeasure(footer, footerView, 200);
					Assert.True(headerView.MeasuredWidth + footerView.MeasuredWidth > recyclerView.Width);
					Assert.Equal(0, MeasureEmptyWidth());

					ResizeAndMeasure(header, headerView, 70);
					ResizeAndMeasure(footer, footerView, 80);
					int remaining = recyclerView.Width - headerView.MeasuredWidth - footerView.MeasuredWidth;
					Assert.True(remaining > 1);
					Assert.InRange(MeasureEmptyWidth(), remaining - 1, remaining + 1);
				}
				finally
				{
					recyclerView.SuppressLayout(false);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HorizontalEmptyViewKeepsFooterVisibleInRightToLeftLayout(bool gridLayout)
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				FlowDirection = FlowDirection.RightToLeft,
				ItemsLayout = CreateEmptyViewTestLayout(gridLayout, ItemsLayoutOrientation.Horizontal, 0),
				Header = new Grid { WidthRequest = 45, HeightRequest = 35 },
				Footer = new Grid { WidthRequest = 65, HeightRequest = 50 },
				EmptyView = new Grid { BackgroundColor = Colors.LightGray }
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertEventually(() =>
				{
					var header = recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView;
					var empty = recyclerView.FindViewHolderForAdapterPosition(1)?.ItemView;
					var footer = recyclerView.FindViewHolderForAdapterPosition(2)?.ItemView;
					if (header is null || empty is null || footer is null || empty.Width <= 0)
						return false;

					return header.Right <= recyclerView.Width - recyclerView.PaddingRight &&
						footer.Left >= recyclerView.PaddingLeft &&
						Math.Abs(header.Right - (recyclerView.Width - recyclerView.PaddingRight)) <= 2 &&
						Math.Abs(empty.Right - header.Left) <= 2 &&
						Math.Abs(footer.Right - empty.Left) <= 2 &&
						Math.Abs(footer.Left - recyclerView.PaddingLeft) <= 2 &&
						!recyclerView.CanScrollHorizontally(-1) && !recyclerView.CanScrollHorizontally(1);
				}, timeout: 5000, message: "The footer did not fit inside the right-to-left horizontal viewport.");
			});
		}

		[Fact]
		public async Task HorizontalEmptyViewIgnoresStaleHeaderSizeAfterReplacement()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = LinearItemsLayout.Horizontal,
				Header = new Grid { WidthRequest = 45, HeightRequest = 35 },
				EmptyView = new Grid()
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertHorizontalEmptyViewLayout(recyclerView, true, false, 0);
				var adapter = Assert.IsType<EmptyViewAdapter>(recyclerView.GetAdapter());
				var oldHeader = recyclerView.FindViewHolderForAdapterPosition(0);
				var empty = recyclerView.FindViewHolderForAdapterPosition(1).ItemView;
				Assert.Equal((int)recyclerView.Context.ToPixels(45), oldHeader.ItemView.MeasuredWidth);

				recyclerView.SuppressLayout(true);
				try
				{
					adapter.Header = new Grid { WidthRequest = 80, HeightRequest = 35 };
					Assert.Same(recyclerView, oldHeader.ItemView.Parent);
					Assert.Same(adapter, oldHeader.BindingAdapter);
					Assert.Equal(0, oldHeader.BindingAdapterPosition);
					Assert.NotEqual(oldHeader.ItemViewType, adapter.GetItemViewType(0));

					int MeasureEmptyWidth()
					{
						empty.ForceLayout();
						empty.Measure(0, 0);
						return empty.MeasuredWidth;
					}

					Assert.Equal(0, MeasureEmptyWidth());
					adapter.ReportSideSize(recyclerView, oldHeader);
					Assert.Equal(0, MeasureEmptyWidth());
				}
				finally
				{
					recyclerView.SuppressLayout(false);
				}

				adapter.NotifyItemChanged(0);
				await AssertEventually(() =>
					recyclerView.FindViewHolderForAdapterPosition(0) is { } header &&
					!ReferenceEquals(oldHeader, header) &&
					header.ItemView.Width == (int)recyclerView.Context.ToPixels(80));
				await AssertHorizontalEmptyViewLayout(recyclerView, true, false, 0);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HorizontalEmptyViewTracksLayoutAndHeaderFooterChanges(bool gridLayout)
		{
			SetupBuilder();

			var header = new Grid { WidthRequest = 45, HeightRequest = 35 };
			var footer = new Grid { WidthRequest = 65, HeightRequest = 50 };
			var items = new ObservableCollection<string>();
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = CreateEmptyViewTestLayout(gridLayout, ItemsLayoutOrientation.Vertical, 12),
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label { Text = "Item" }),
				Header = header,
				Footer = footer,
				EmptyView = new Grid { BackgroundColor = Colors.LightGray }
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;

				collectionView.ItemsLayout = CreateEmptyViewTestLayout(gridLayout, ItemsLayoutOrientation.Horizontal, 12);
				await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 12);

				header.WidthRequest = 60;
				footer.WidthRequest = 70;
				await AssertEventually(() =>
					recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView.Width == (int)recyclerView.Context.ToPixels(60) &&
					recyclerView.FindViewHolderForAdapterPosition(2)?.ItemView.Width == (int)recyclerView.Context.ToPixels(70));
				await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 12);

				header = new Grid { WidthRequest = 80, HeightRequest = 35 };
				footer = new Grid { WidthRequest = 90, HeightRequest = 50 };
				collectionView.Header = header;
				collectionView.Footer = footer;
				await AssertEventually(() =>
					recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView.Width == (int)recyclerView.Context.ToPixels(80) &&
					recyclerView.FindViewHolderForAdapterPosition(2)?.ItemView.Width == (int)recyclerView.Context.ToPixels(90));
				await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 12);

				if (collectionView.ItemsLayout is GridItemsLayout grid)
					grid.HorizontalItemSpacing = 24;
				else
					((LinearItemsLayout)collectionView.ItemsLayout).ItemSpacing = 24;
				await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 24);

				collectionView.WidthRequest = 250;
				await AssertEventually(() => Math.Abs(collectionView.Width - 250) <= 1);
				await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 24);

				items.Add("Item");
				await AssertEventually(() => recyclerView.GetAdapter() is not EmptyViewAdapter);
				items.Clear();
				await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 24);

				collectionView.Footer = null;
				await AssertHorizontalEmptyViewLayout(recyclerView, true, false, 24);
				collectionView.Header = null;
				await AssertHorizontalEmptyViewLayout(recyclerView, false, false, 24);
				collectionView.Footer = footer;
				await AssertHorizontalEmptyViewLayout(recyclerView, false, true, 24);
				collectionView.Header = header;
				await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 24);

				header.HeightRequest = 40;
				footer.HeightRequest = 48;
				collectionView.ItemsLayout = CreateEmptyViewTestLayout(gridLayout, ItemsLayoutOrientation.Vertical, 0);
				await AssertVerticalEmptyViewLayout(recyclerView);

				collectionView.ItemsLayout = CreateEmptyViewTestLayout(gridLayout, ItemsLayoutOrientation.Horizontal, 24);
				await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 24);
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, true)]
		public async Task VerticalEmptyViewFitsBetweenBoundHeaderAndFooter(bool gridLayout, bool useSelector, bool bindChild)
		{
			SetupBuilder();

			var template = new DataTemplate(() =>
			{
				var view = new Grid();
				var target = view;
				if (bindChild)
				{
					target = new Grid();
					view.Add(target);
				}
				target.SetBinding(VisualElement.HeightRequestProperty, ".");
				return view;
			});
			DataTemplate sideTemplate = useSelector ? new EmptyViewSideTemplateSelector(template) : template;
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = CreateEmptyViewTestLayout(gridLayout, ItemsLayoutOrientation.Vertical, 0),
				Header = 40d,
				Footer = 48d,
				HeaderTemplate = sideTemplate,
				FooterTemplate = sideTemplate,
				EmptyView = new Grid()
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView,
				handler => AssertVerticalEmptyViewLayout(handler.PlatformView));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task VerticalEmptyViewBindsOnlyDisplayedHeaderAndFooterTemplates(bool useSelector)
		{
			SetupBuilder();
			var boundSides = new List<View>();
			DataTemplate CreateSideTemplate(double height) => new DataTemplate(() =>
			{
				var side = new Grid { HeightRequest = height };
				side.BindingContextChanged += (_, _) =>
				{
					if (side.BindingContext is not null)
						boundSides.Add(side);
				};
				return side;
			});

			var headerTemplate = CreateSideTemplate(40);
			var footerTemplate = CreateSideTemplate(48);
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = CreateEmptyViewTestLayout(false, ItemsLayoutOrientation.Vertical, 0),
				ItemsSource = Array.Empty<string>(),
				Header = new object(),
				Footer = new object(),
				HeaderTemplate = useSelector ? new EmptyViewSideTemplateSelector(headerTemplate) : headerTemplate,
				FooterTemplate = useSelector ? new EmptyViewSideTemplateSelector(footerTemplate) : footerTemplate,
				EmptyView = new Grid()
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertVerticalEmptyViewLayout(recyclerView);
				var header = Assert.IsType<TemplatedItemViewHolder>(recyclerView.FindViewHolderForAdapterPosition(0));
				var footer = Assert.IsType<TemplatedItemViewHolder>(recyclerView.FindViewHolderForAdapterPosition(2));
				Assert.Equal(2, boundSides.Count);
				Assert.Contains(header.View, boundSides);
				Assert.Contains(footer.View, boundSides);
			});
		}

		const string ContextBoundFooterDescription = nameof(ContextBoundFooterDescription);
		const string MemberBoundFooterDescription = nameof(MemberBoundFooterDescription);
		const string ContextBoundFooterAutomationId = nameof(ContextBoundFooterAutomationId);
		const string ContextBoundFooterZIndex = nameof(ContextBoundFooterZIndex);
		const string ContextBoundFooterHeadingLevel = nameof(ContextBoundFooterHeadingLevel);
		const string ContextBoundFooterClassId = nameof(ContextBoundFooterClassId);
		const string MemberBoundFooterClassId = nameof(MemberBoundFooterClassId);
		const string ContextBoundFooterOpacity = nameof(ContextBoundFooterOpacity);
		const string ContextBoundFooterTranslationX = nameof(ContextBoundFooterTranslationX);
		const string ContextBoundFooterAnchorX = nameof(ContextBoundFooterAnchorX);
		const string ContextBoundFooterAnchorY = nameof(ContextBoundFooterAnchorY);
		const string ContextBoundFooterRotation = nameof(ContextBoundFooterRotation);
		const string ContextBoundFooterRotationX = nameof(ContextBoundFooterRotationX);
		const string ContextBoundFooterRotationY = nameof(ContextBoundFooterRotationY);
		const string ContextBoundFooterInputTransparent = nameof(ContextBoundFooterInputTransparent);
		const string ContextBoundFooterBackgroundColor = nameof(ContextBoundFooterBackgroundColor);
		const string LiteralTrueFooterVisibility = nameof(LiteralTrueFooterVisibility);
		const string RightToLeftFooterFlowDirection = nameof(RightToLeftFooterFlowDirection);

		[Theory]
		[InlineData(null, null, false)]
		[InlineData(null, nameof(VisualElement.AnchorX), false)]
		[InlineData(null, nameof(VisualElement.AnchorY), false)]
		[InlineData(null, nameof(VisualElement.AnchorX), false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(VisualElement.AnchorY), false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(VisualElement.AnchorX), false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.AnchorY), false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.AnchorX), false, typeof(ContentView))]
		[InlineData(null, nameof(VisualElement.AnchorY), false, typeof(ContentView))]
		[InlineData(null, nameof(VisualElement.TranslationX), false)]
		[InlineData(null, nameof(VisualElement.TranslationX), false, typeof(FooterGrid))]
		[InlineData(null, nameof(VisualElement.TranslationX), false, typeof(HorizontalFooterStack))]
		[InlineData(null, nameof(VisualElement.TranslationX), false, typeof(FooterStack))]
		[InlineData(null, nameof(VisualElement.TranslationY), false)]
		[InlineData(null, nameof(VisualElement.Rotation), false)]
		[InlineData(null, nameof(VisualElement.Rotation), false, typeof(FooterGrid))]
		[InlineData(null, nameof(VisualElement.RotationX), false)]
		[InlineData(null, nameof(VisualElement.RotationY), false)]
		[InlineData(null, nameof(VisualElement.Scale), false)]
		[InlineData(null, nameof(VisualElement.Scale), false, typeof(Grid), true)]
		[InlineData(null, nameof(VisualElement.Scale), false, typeof(Grid), true, false, false, 1)]
		[InlineData(null, nameof(VisualElement.Scale), false, typeof(Grid), true, false, false, 2)]
		[InlineData(null, nameof(VisualElement.Scale), false, typeof(FooterGrid))]
		[InlineData(null, nameof(VisualElement.Scale), false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(VisualElement.Scale), false, typeof(VerticalStackLayout), true)]
		[InlineData(null, nameof(VisualElement.Scale), false, typeof(VerticalStackLayout), true, false, false, 1)]
		[InlineData(null, nameof(VisualElement.Scale), false, typeof(FooterStack))]
		[InlineData(null, nameof(VisualElement.Scale), false, typeof(FooterStack), true)]
		[InlineData(null, nameof(VisualElement.Scale), false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.Scale), false, typeof(HorizontalStackLayout), true)]
		[InlineData(null, nameof(VisualElement.Scale), false, typeof(HorizontalStackLayout), true, false, false, 1)]
		[InlineData(null, nameof(VisualElement.ScaleX), false)]
		[InlineData(null, nameof(VisualElement.ScaleY), false)]
		[InlineData(null, nameof(VisualElement.Opacity), false)]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(Grid), false, true)]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(Grid), true)]
		[InlineData(null, ContextBoundFooterOpacity, false, typeof(ContentView))]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterOpacity, false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterOpacity, false, typeof(Grid), true)]
		[InlineData(null, ContextBoundFooterOpacity, false, typeof(Grid), true, false, false, 1)]
		[InlineData(null, ContextBoundFooterAnchorX, false)]
		[InlineData(null, ContextBoundFooterAnchorY, false)]
		[InlineData(null, ContextBoundFooterRotation, false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterRotation, false, typeof(HorizontalStackLayout))]
		[InlineData(null, ContextBoundFooterRotation, false, typeof(Grid))]
		[InlineData(null, ContextBoundFooterRotationX, false, typeof(Grid))]
		[InlineData(null, ContextBoundFooterRotationY, false, typeof(Grid))]
		[InlineData(null, ContextBoundFooterTranslationX, false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterTranslationX, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(VerticalStackLayout), true)]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(FooterStack))]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(FooterStack), true)]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(FooterGrid))]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(ContentView))]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(FooterContentView))]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(FooterContentView), false, false, true)]
		[InlineData(null, nameof(VisualElement.InputTransparent), false)]
		[InlineData(null, nameof(VisualElement.InputTransparent), false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterInputTransparent, false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterInputTransparent, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.InputTransparent), false, typeof(FooterGrid))]
		[InlineData(null, ContextBoundFooterInputTransparent, false, typeof(ContentView))]
		[InlineData(null, nameof(VisualElement.InputTransparent), false, typeof(ContentView))]
		[InlineData(null, nameof(VisualElement.InputTransparent), false, typeof(ContentView), true)]
		[InlineData(null, nameof(VisualElement.InputTransparent), false, typeof(ContentView), true, false, false, 0, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.IsEnabled), false)]
		[InlineData(null, nameof(VisualElement.IsEnabled), false, typeof(Grid), true)]
		[InlineData(null, nameof(VisualElement.IsEnabled), false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(VisualElement.IsEnabled), false, typeof(VerticalStackLayout), true)]
		[InlineData(null, nameof(VisualElement.IsEnabled), false, typeof(HorizontalStackLayout), true)]
		[InlineData(null, nameof(VisualElement.IsEnabled), false, typeof(FooterGrid))]
		[InlineData(null, nameof(VisualElement.IsEnabled), false, typeof(ContentView))]
		[InlineData(null, nameof(VisualElement.IsEnabled), false, typeof(ContentView), true)]
		[InlineData(null, nameof(VisualElement.IsEnabled), false, typeof(ContentView), true, false, false, 0, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.IsEnabled), false, typeof(FooterContentView))]
		[InlineData(null, nameof(VisualElement.IsVisible), false)]
		[InlineData(null, LiteralTrueFooterVisibility, false)]
		[InlineData(null, nameof(VisualElement.IsVisible), false, typeof(Grid), false, false, false, 0, true)]
		[InlineData(null, nameof(VisualElement.BackgroundColor), false)]
		[InlineData(null, nameof(VisualElement.Background), false)]
		[InlineData(null, nameof(VisualElement.Background), false, typeof(Grid), true)]
		[InlineData(null, nameof(VisualElement.Background), false, typeof(Grid), true, false, false, 1)]
		[InlineData(null, nameof(VisualElement.Background), false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(VisualElement.Background), false, typeof(VerticalStackLayout), true)]
		[InlineData(null, nameof(VisualElement.Background), false, typeof(VerticalStackLayout), true, false, false, 1)]
		[InlineData(null, nameof(VisualElement.Background), false, typeof(FooterStack))]
		[InlineData(null, nameof(VisualElement.Background), false, typeof(HorizontalFooterStack))]
		[InlineData(null, nameof(VisualElement.Background), false, typeof(HorizontalStackLayout), true)]
		[InlineData(null, nameof(VisualElement.Background), false, typeof(HorizontalStackLayout), true, false, false, 1)]
		[InlineData(null, nameof(VisualElement.Background), false, typeof(FooterGrid))]
		[InlineData(null, nameof(VisualElement.Background), false, typeof(FooterContentView))]
		[InlineData(null, nameof(VisualElement.Background), false, typeof(ContentView), true, false, false, 0, false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(VisualElement.Scale), false, typeof(ContentView), true, false, false, 0, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.BackgroundColor), false, typeof(FooterGrid))]
		[InlineData(null, nameof(VisualElement.BackgroundColor), false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterBackgroundColor, false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterBackgroundColor, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.BackgroundColor), false, typeof(ContentView))]
		[InlineData(null, ContextBoundFooterBackgroundColor, false, typeof(ContentView))]
		[InlineData(null, nameof(VisualElement.BackgroundColor), false, typeof(ContentView), true, false, false, 0, false, typeof(HorizontalStackLayout))]
		[InlineData(null, ContextBoundFooterBackgroundColor, false, typeof(ContentView), true, false, false, 0, false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterBackgroundColor, false, typeof(ContentView), true, false, false, 0, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.Background), false, typeof(ContentView))]
		[InlineData(null, nameof(VisualElement.Background), false, typeof(ContentView), true)]
		[InlineData(null, nameof(VisualElement.TranslationY), false, typeof(ContentView))]
		[InlineData(null, nameof(VisualElement.TranslationX), false, typeof(FooterContentView))]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(ContentView), true)]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(ContentView), true, false, false, 0, false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(ContentView), true, false, false, 0, false, typeof(HorizontalStackLayout))]
		[InlineData(null, ContextBoundFooterOpacity, false, typeof(ContentView), true, false, false, 0, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(HorizontalStackLayout))]
		[InlineData(null, ContextBoundFooterOpacity, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.Opacity), false, typeof(HorizontalStackLayout), true)]
		[InlineData(null, nameof(VisualElement.ZIndex), false)]
		[InlineData(null, nameof(VisualElement.ZIndex), false, typeof(Grid), true)]
		[InlineData(null, nameof(VisualElement.ZIndex), false, typeof(FooterGrid))]
		[InlineData(null, nameof(VisualElement.ZIndex), false, typeof(FooterGrid), true)]
		[InlineData(null, nameof(VisualElement.ZIndex), false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(VisualElement.ZIndex), false, typeof(VerticalStackLayout), true)]
		[InlineData(null, nameof(VisualElement.ZIndex), false, typeof(FooterStack))]
		[InlineData(null, nameof(VisualElement.ZIndex), false, typeof(FooterStack), true)]
		[InlineData(null, nameof(VisualElement.ZIndex), false, typeof(ContentView))]
		[InlineData(null, ContextBoundFooterZIndex, false, typeof(ContentView))]
		[InlineData(null, ContextBoundFooterZIndex, false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterZIndex, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.ZIndex), false, typeof(ContentView), true)]
		[InlineData(null, nameof(VisualElement.ZIndex), false, typeof(ContentView), true, false, false, 0, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.ZIndex), false, typeof(FooterContentView))]
		[InlineData(null, nameof(VisualElement.ZIndex), false, typeof(HorizontalStackLayout), true)]
		[InlineData(null, nameof(Element.AutomationId), false)]
		[InlineData(null, nameof(Element.AutomationId), false, typeof(Grid), true)]
		[InlineData(null, ContextBoundFooterAutomationId, false, typeof(Grid), true)]
		[InlineData(null, nameof(Element.AutomationId), false, typeof(FooterGrid))]
		[InlineData(null, nameof(Element.AutomationId), false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterAutomationId, false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(Element.AutomationId), false, typeof(VerticalStackLayout), true)]
		[InlineData(null, nameof(Element.AutomationId), false, typeof(FooterStack))]
		[InlineData(null, nameof(Element.AutomationId), false, typeof(FooterStack), true)]
		[InlineData(null, nameof(Element.AutomationId), false, typeof(ContentView))]
		[InlineData(null, ContextBoundFooterAutomationId, false, typeof(ContentView))]
		[InlineData(null, nameof(Element.AutomationId), false, typeof(ContentView), true)]
		[InlineData(null, nameof(Element.AutomationId), false, typeof(ContentView), true, false, false, 0, false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(Element.AutomationId), false, typeof(FooterContentView))]
		[InlineData(null, nameof(Element.AutomationId), false, typeof(HorizontalStackLayout))]
		[InlineData(null, ContextBoundFooterAutomationId, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(Element.AutomationId), false, typeof(HorizontalStackLayout), true)]
		[InlineData(null, nameof(Element.AutomationId), false, typeof(HorizontalFooterStack))]
		[InlineData(null, nameof(VisualElement.HeightRequest), false)]
		[InlineData(null, nameof(VisualElement.MinimumHeightRequest), false, typeof(Grid))]
		[InlineData(null, nameof(VisualElement.HeightRequest), false, typeof(FooterGrid))]
		[InlineData(null, nameof(VisualElement.HeightRequest), false, typeof(ContentView))]
		[InlineData(null, nameof(VisualElement.HeightRequest), false, typeof(FooterContentView))]
		[InlineData(null, nameof(VisualElement.HeightRequest), false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(VisualElement.HeightRequest), false, typeof(FooterStack))]
		[InlineData(null, nameof(VisualElement.HeightRequest), false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.HeightRequest), false, typeof(HorizontalFooterStack))]
		[InlineData(null, nameof(VisualElement.WidthRequest), false)]
		[InlineData(null, nameof(VisualElement.WidthRequest), false, typeof(FooterGrid))]
		[InlineData(null, nameof(VisualElement.WidthRequest), false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(VisualElement.WidthRequest), false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(VisualElement.WidthRequest), false, typeof(ContentView))]
		[InlineData(null, nameof(VisualElement.WidthRequest), false, typeof(ContentView), true, false, false, 0, false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(VisualElement.WidthRequest), false, typeof(FooterContentView))]
		[InlineData(null, nameof(VisualElement.WidthRequest), false, typeof(Grid), false, false, false, 0, true)]
		[InlineData(null, nameof(SemanticProperties.DescriptionProperty), false)]
		[InlineData(null, nameof(SemanticProperties.DescriptionProperty), false, typeof(FooterGrid))]
		[InlineData(null, ContextBoundFooterDescription, false)]
		[InlineData(null, ContextBoundFooterDescription, false, typeof(Grid), false, false, false, 0, true)]
		[InlineData(null, MemberBoundFooterDescription, false)]
		[InlineData(null, nameof(SemanticProperties.DescriptionProperty), false, typeof(Grid), true)]
		[InlineData(null, nameof(SemanticProperties.DescriptionProperty), false, typeof(Grid), true, false, false, 1)]
		[InlineData(null, nameof(SemanticProperties.DescriptionProperty), false, typeof(ContentView))]
		[InlineData(null, ContextBoundFooterDescription, false, typeof(ContentView))]
		[InlineData(null, nameof(SemanticProperties.DescriptionProperty), false, typeof(FooterContentView))]
		[InlineData(null, nameof(SemanticProperties.DescriptionProperty), false, typeof(ContentView), true)]
		[InlineData(null, nameof(SemanticProperties.DescriptionProperty), false, typeof(ContentView), true, false, false, 0, false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(SemanticProperties.DescriptionProperty), false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterDescription, false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(SemanticProperties.DescriptionProperty), false, typeof(VerticalStackLayout), true)]
		[InlineData(null, nameof(SemanticProperties.DescriptionProperty), false, typeof(HorizontalStackLayout))]
		[InlineData(null, ContextBoundFooterDescription, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(SemanticProperties.DescriptionProperty), false, typeof(HorizontalStackLayout), true)]
		[InlineData(null, nameof(SemanticProperties.DescriptionProperty), false, typeof(Grid), false, false, false, 0, true)]
		[InlineData(null, nameof(SemanticProperties.HintProperty), false)]
		[InlineData(null, nameof(SemanticProperties.HintProperty), false, typeof(FooterGrid))]
		[InlineData(null, nameof(SemanticProperties.HintProperty), false, typeof(Grid), false, false, false, 0, true)]
		[InlineData(null, nameof(SemanticProperties.HintProperty), false, typeof(ContentView))]
		[InlineData(null, nameof(SemanticProperties.HintProperty), false, typeof(FooterContentView))]
		[InlineData(null, nameof(SemanticProperties.HintProperty), false, typeof(ContentView), true)]
		[InlineData(null, nameof(SemanticProperties.HintProperty), false, typeof(ContentView), true, false, false, 0, false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(SemanticProperties.HintProperty), false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(SemanticProperties.HintProperty), false, typeof(VerticalStackLayout), true)]
		[InlineData(null, nameof(SemanticProperties.HintProperty), false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(SemanticProperties.HintProperty), false, typeof(HorizontalStackLayout), true)]
		[InlineData(null, nameof(SemanticProperties.HeadingLevelProperty), false)]
		[InlineData(null, nameof(SemanticProperties.HeadingLevelProperty), false, typeof(Grid), true)]
		[InlineData(null, nameof(SemanticProperties.HeadingLevelProperty), false, typeof(Grid), false, false, false, 0, true)]
		[InlineData(null, nameof(SemanticProperties.HeadingLevelProperty), false, typeof(ContentView))]
		[InlineData(null, ContextBoundFooterHeadingLevel, false, typeof(ContentView))]
		[InlineData(null, ContextBoundFooterHeadingLevel, false, typeof(Grid))]
		[InlineData(null, nameof(SemanticProperties.HeadingLevelProperty), false, typeof(FooterContentView))]
		[InlineData(null, nameof(SemanticProperties.HeadingLevelProperty), false, typeof(ContentView), true)]
		[InlineData(null, nameof(SemanticProperties.HeadingLevelProperty), false, typeof(ContentView), true, false, false, 0, false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(SemanticProperties.HeadingLevelProperty), false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterHeadingLevel, false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(SemanticProperties.HeadingLevelProperty), false, typeof(HorizontalStackLayout))]
		[InlineData(null, ContextBoundFooterHeadingLevel, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(SemanticProperties.HeadingLevelProperty), false, typeof(HorizontalStackLayout), true)]
		[InlineData(null, nameof(Element.ClassId), false)]
		[InlineData(null, ContextBoundFooterClassId, false)]
		[InlineData(null, ContextBoundFooterClassId, false, typeof(Grid), true)]
		[InlineData(null, MemberBoundFooterClassId, false)]
		[InlineData(null, MemberBoundFooterClassId, false, typeof(ContentView))]
		[InlineData(null, ContextBoundFooterClassId, false, typeof(Grid), false, false, false, 0, true)]
		[InlineData(null, nameof(Element.ClassId), false, typeof(FooterGrid))]
		[InlineData(null, nameof(Element.ClassId), false, typeof(Grid), true)]
		[InlineData(null, nameof(Element.ClassId), false, typeof(Grid), true, false, false, 0, true)]
		[InlineData(null, nameof(Element.ClassId), false, typeof(Grid), false, false, false, 0, true)]
		[InlineData(null, nameof(Element.ClassId), false, typeof(Grid), true, false, false, 1)]
		[InlineData(null, nameof(Element.ClassId), false, typeof(ContentView))]
		[InlineData(null, nameof(Element.ClassId), false, typeof(FooterContentView))]
		[InlineData(null, nameof(Element.ClassId), false, typeof(ContentView), true)]
		[InlineData(null, nameof(Element.ClassId), false, typeof(ContentView), true, false, false, 0, false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterClassId, false, typeof(VerticalStackLayout))]
		[InlineData(null, ContextBoundFooterClassId, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(Element.ClassId), false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(Element.ClassId), false, typeof(FooterStack))]
		[InlineData(null, nameof(Element.ClassId), false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(Element.ClassId), false, typeof(HorizontalFooterStack))]
		[InlineData(null, nameof(Grid.RowSpacing), false)]
		[InlineData(null, nameof(Grid.RowSpacing), false, typeof(Grid), false, false, false, 0, true)]
		[InlineData(null, nameof(Grid.ColumnSpacing), false)]
		[InlineData(null, nameof(VisualElement.FlowDirection), false)]
		[InlineData(null, RightToLeftFooterFlowDirection, false)]
		[InlineData(null, nameof(Layout.Padding), false)]
		[InlineData(null, nameof(Layout.Padding), false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(Layout.Padding), false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(RowDefinition.HeightProperty), false)]
		[InlineData(null, nameof(BindableObject.BindingContext), false)]
		[InlineData(null, nameof(BindableObject.BindingContext), false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(BindableObject.BindingContext), false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(BindableObject.BindingContext), false, typeof(ContentView))]
		[InlineData(null, nameof(BindableObject.BindingContext), false, typeof(ContentView), true, false, false, 0, false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(View.Margin), false)]
		[InlineData(null, nameof(View.Margin), false, typeof(VerticalStackLayout))]
		[InlineData(null, nameof(View.Margin), false, typeof(HorizontalStackLayout))]
		[InlineData(null, nameof(View.Margin), false, typeof(ContentView))]
		[InlineData(null, nameof(View.Margin), false, typeof(ContentView), true, false, false, 0, false, typeof(HorizontalStackLayout))]
		[InlineData(0d, null, false)]
		[InlineData(0d, null, true)]
		[InlineData(48d, null, false)]
		public async Task VerticalEmptyViewStartsWithSpaceReservedForFooterTemplate(double? footerHeight, string footerBinding, bool bindDescendantHeight, Type footerType = null, bool addEmptyChild = false, bool addPaintOnlyTrigger = false, bool bindZeroHeight = false, int additionalEmptyChildren = 0, bool addAutoRow = false, Type emptyChildType = null)
		{
			SetupBuilder();
			var descriptionFooter = footerBinding == MemberBoundFooterDescription ? new { Description = "footer" } : null;
			var classIdFooter = footerBinding == MemberBoundFooterClassId ? new { Id = "footer" } : null;
			var empty = new Grid();
			var allocatedHeights = new List<double>();
			empty.SizeChanged += (_, _) => allocatedHeights.Add(empty.Height);
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = Array.Empty<string>(),
				Footer = bindDescendantHeight ? 20d
					: footerBinding is ContextBoundFooterTranslationX or ContextBoundFooterRotationX or ContextBoundFooterRotationY ? 0d
					: footerBinding == ContextBoundFooterZIndex ? 1
					: footerBinding == ContextBoundFooterHeadingLevel ? SemanticHeadingLevel.Level1
					: footerBinding == ContextBoundFooterRotation && footerType == typeof(Grid) ? 0d
					: footerBinding is ContextBoundFooterAnchorX or ContextBoundFooterAnchorY or ContextBoundFooterRotation ? 0.25d
					: addPaintOnlyTrigger || footerBinding == ContextBoundFooterOpacity ? 0.5d
					: footerBinding == ContextBoundFooterInputTransparent ? false
					: footerBinding == ContextBoundFooterBackgroundColor ? Colors.Red
					: footerBinding is ContextBoundFooterAutomationId or ContextBoundFooterDescription or ContextBoundFooterClassId or LiteralTrueFooterVisibility ||
						(footerBinding == nameof(SemanticProperties.DescriptionProperty) && footerType == typeof(FooterGrid)) ? "footer"
					: footerBinding == MemberBoundFooterClassId ? classIdFooter
					: descriptionFooter,
				FooterTemplate = new DataTemplate(() =>
				{
					View footer = footerType == typeof(ContentView) ? new ContentView()
						: footerType == typeof(FooterContentView) ? new FooterContentView()
						: footerType == typeof(VerticalStackLayout) ? new VerticalStackLayout()
						: footerType == typeof(FooterStack) ? new FooterStack()
						: footerType == typeof(HorizontalStackLayout) ? new HorizontalStackLayout()
						: footerType == typeof(HorizontalFooterStack) ? new HorizontalFooterStack()
						: footerType == typeof(FooterGrid) ? new FooterGrid()
						: new Grid();
					if (addAutoRow)
						((Grid)footer).RowDefinitions.Add(new RowDefinition(GridLength.Auto));
					if (footerHeight is double height)
						footer.HeightRequest = height;
					if (bindZeroHeight)
						footer.SetBinding(VisualElement.HeightRequestProperty, new Binding(".", source: 0d));
					if (bindDescendantHeight)
					{
						var child = new Grid();
						child.SetBinding(VisualElement.HeightRequestProperty, ".");
						((Layout)footer).Add(child);
					}
					else if (addEmptyChild)
					{
						if (footer is ContentView contentView)
							contentView.Content = emptyChildType == typeof(VerticalStackLayout) ? new VerticalStackLayout()
								: emptyChildType == typeof(HorizontalStackLayout) ? new HorizontalStackLayout() : new Grid();
						else
						{
							var layout = (Layout)footer;
							for (int i = 0; i <= additionalEmptyChildren; i++)
								layout.Add(new Grid());
						}
					}
					if (addPaintOnlyTrigger)
					{
						footer.Triggers.Add(new Trigger(typeof(Grid))
						{
							Property = VisualElement.OpacityProperty,
							Value = 0.5d,
							Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Red } }
						});
						footer.SetBinding(VisualElement.OpacityProperty, new Binding(".") { TargetNullValue = 1d });
					}
					else if (footerBinding == nameof(VisualElement.TranslationX))
						footer.SetBinding(VisualElement.TranslationXProperty, new Binding(".", source: 0d));
					else if (footerBinding == ContextBoundFooterTranslationX)
						footer.SetBinding(VisualElement.TranslationXProperty, new Binding(".") { TargetNullValue = 1d });
					else if (footerBinding == nameof(VisualElement.TranslationY))
						footer.SetBinding(VisualElement.TranslationYProperty, new Binding(".", source: 0d));
					else if (footerBinding == nameof(VisualElement.AnchorX))
						footer.SetBinding(VisualElement.AnchorXProperty, new Binding(".", source: 0.5d));
					else if (footerBinding == nameof(VisualElement.AnchorY))
						footer.SetBinding(VisualElement.AnchorYProperty, new Binding(".", source: 0.5d));
					else if (footerBinding == ContextBoundFooterAnchorX)
						footer.SetBinding(VisualElement.AnchorXProperty, ".");
					else if (footerBinding == ContextBoundFooterAnchorY)
						footer.SetBinding(VisualElement.AnchorYProperty, ".");
					else if (footerBinding == ContextBoundFooterRotation)
						footer.SetBinding(VisualElement.RotationProperty, ".");
					else if (footerBinding is ContextBoundFooterRotationX or ContextBoundFooterRotationY)
					{
						var property = footerBinding == ContextBoundFooterRotationX ? VisualElement.RotationXProperty : VisualElement.RotationYProperty;
						footer.SetBinding(property, ".");
					}
					else if (footerBinding == nameof(VisualElement.Rotation))
						footer.SetBinding(VisualElement.RotationProperty, new Binding(".", source: 0d));
					else if (footerBinding == nameof(VisualElement.RotationX))
						footer.SetBinding(VisualElement.RotationXProperty, new Binding(".", source: 0d));
					else if (footerBinding == nameof(VisualElement.RotationY))
						footer.SetBinding(VisualElement.RotationYProperty, new Binding(".", source: 0d));
					else if (footerBinding == nameof(VisualElement.Scale))
						footer.SetBinding(VisualElement.ScaleProperty, new Binding(".", source: 1d));
					else if (footerBinding == nameof(VisualElement.ScaleX))
						footer.SetBinding(VisualElement.ScaleXProperty, new Binding(".", source: 1d));
					else if (footerBinding == nameof(VisualElement.ScaleY))
						footer.SetBinding(VisualElement.ScaleYProperty, new Binding(".", source: 1d));
					else if (footerBinding == nameof(VisualElement.Opacity))
						footer.SetBinding(VisualElement.OpacityProperty, new Binding(".", source: 0.5d));
					else if (footerBinding == ContextBoundFooterOpacity)
						footer.SetBinding(VisualElement.OpacityProperty, ".");
					else if (footerBinding == ContextBoundFooterInputTransparent)
						footer.SetBinding(VisualElement.InputTransparentProperty, ".");
					else if (footerBinding == nameof(VisualElement.InputTransparent))
					{
						bool inputTransparent = addEmptyChild && emptyChildType is null;
						footer.SetBinding(VisualElement.InputTransparentProperty, new Binding(".", source: inputTransparent));
					}
					else if (footerBinding == nameof(VisualElement.IsEnabled))
						footer.SetBinding(VisualElement.IsEnabledProperty, new Binding(".", source: true));
					else if (footerBinding == nameof(VisualElement.IsVisible))
						footer.SetBinding(VisualElement.IsVisibleProperty, new Binding(".", source: false));
					else if (footerBinding == LiteralTrueFooterVisibility)
						footer.SetBinding(VisualElement.IsVisibleProperty, new Binding(".", source: true));
					else if (footerBinding == nameof(VisualElement.BackgroundColor))
						footer.SetBinding(VisualElement.BackgroundColorProperty, new Binding(".", source: Colors.Red));
					else if (footerBinding == ContextBoundFooterBackgroundColor)
						footer.SetBinding(VisualElement.BackgroundColorProperty, ".");
					else if (footerBinding == nameof(VisualElement.Background))
						footer.SetBinding(VisualElement.BackgroundProperty, new Binding(".", source: new SolidColorBrush(Colors.Red)));
					else if (footerBinding == nameof(VisualElement.ZIndex))
						footer.SetBinding(VisualElement.ZIndexProperty, new Binding(".", source: 1));
					else if (footerBinding == ContextBoundFooterZIndex)
						footer.SetBinding(VisualElement.ZIndexProperty, ".");
					else if (footerBinding == ContextBoundFooterHeadingLevel)
						footer.SetBinding(SemanticProperties.HeadingLevelProperty, ".");
					else if (footerBinding == ContextBoundFooterAutomationId)
						footer.SetBinding(Element.AutomationIdProperty, ".");
					else if (footerBinding == nameof(Element.AutomationId))
						footer.SetBinding(Element.AutomationIdProperty, new Binding(".", source: "footer"));
					else if (footerBinding == nameof(Element.ClassId))
						footer.SetBinding(Element.ClassIdProperty, new Binding(".", source: "footer"));
					else if (footerBinding == ContextBoundFooterClassId)
						footer.SetBinding(Element.ClassIdProperty, ".");
					else if (footerBinding == MemberBoundFooterClassId)
						footer.SetBinding(Element.ClassIdProperty, nameof(classIdFooter.Id));
					else if (footerBinding == nameof(VisualElement.HeightRequest))
						footer.SetBinding(VisualElement.HeightRequestProperty, new Binding(".", source: 0d));
					else if (footerBinding == nameof(VisualElement.MinimumHeightRequest))
						footer.SetBinding(VisualElement.MinimumHeightRequestProperty, new Binding(".", source: 0d));
					else if (footerBinding == nameof(VisualElement.WidthRequest))
						footer.SetBinding(VisualElement.WidthRequestProperty, new Binding(".", source: 100d));
					else if (footerBinding == nameof(SemanticProperties.DescriptionProperty))
						footer.SetBinding(SemanticProperties.DescriptionProperty, new Binding(".", source: "footer"));
					else if (footerBinding == ContextBoundFooterDescription)
						footer.SetBinding(SemanticProperties.DescriptionProperty, ".");
					else if (footerBinding == MemberBoundFooterDescription)
						footer.SetBinding(SemanticProperties.DescriptionProperty, nameof(descriptionFooter.Description));
					else if (footerBinding == nameof(SemanticProperties.HintProperty))
						footer.SetBinding(SemanticProperties.HintProperty, new Binding(".", source: "footer"));
					else if (footerBinding == nameof(SemanticProperties.HeadingLevelProperty))
						footer.SetBinding(SemanticProperties.HeadingLevelProperty, new Binding(".", source: SemanticHeadingLevel.Level1));
					else if (footerBinding == nameof(Grid.RowSpacing))
						footer.SetBinding(Grid.RowSpacingProperty, new Binding(".", source: 6d));
					else if (footerBinding == nameof(Grid.ColumnSpacing))
						footer.SetBinding(Grid.ColumnSpacingProperty, new Binding(".", source: 6d));
					else if (footerBinding is nameof(VisualElement.FlowDirection) or RightToLeftFooterFlowDirection)
					{
						var direction = footerBinding == RightToLeftFooterFlowDirection ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
						footer.SetBinding(VisualElement.FlowDirectionProperty, new Binding(".", source: direction));
					}
					else if (footerBinding == nameof(Layout.Padding))
					{
						var layout = (Layout)footer;
						layout.Padding = new Thickness(1);
						layout.SetBinding(Layout.PaddingProperty, new Binding(".", source: new Thickness(0)));
					}
					else if (footerBinding == nameof(RowDefinition.HeightProperty))
					{
						var row = new RowDefinition();
						row.SetBinding(RowDefinition.HeightProperty, new Binding(".", source: new GridLength(0)));
						((Grid)footer).RowDefinitions.Add(row);
					}
					else if (footerBinding == nameof(BindableObject.BindingContext))
						footer.SetBinding(BindableObject.BindingContextProperty, new Binding(".", source: new object()));
					else if (footerBinding == nameof(View.Margin))
					{
						footer.Margin = new Thickness(1);
						footer.SetBinding(View.MarginProperty, new Binding(".", source: new Thickness(0)));
					}
					return footer;
				}),
				EmptyView = empty
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				var footerPixels = recyclerView.Context.ToPixels(footerHeight.GetValueOrDefault());
				await AssertEventually(() => allocatedHeights.Count > 0 &&
					recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView.Height > 0 &&
					(footerHeight.GetValueOrDefault() == 0 || recyclerView.FindViewHolderForAdapterPosition(1)?.ItemView.Height > 0));
				var expectedHeight = recyclerView.Context.FromPixels(recyclerView.Height - footerPixels);
				Assert.InRange(allocatedHeights[0], expectedHeight - 1, expectedHeight + 1);
				// Check the unbound state without running assertions during native measurement.
				var footer = Assert.IsAssignableFrom<View>(collectionView.FooterTemplate.CreateContent());
				switch (footerBinding)
				{
					case ContextBoundFooterTranslationX:
						Assert.Equal(1d, footer.TranslationX);
						break;
					case ContextBoundFooterRotationX:
					case ContextBoundFooterRotationY:
						Assert.True(footer.GetIsBound(footerBinding == ContextBoundFooterRotationX
							? VisualElement.RotationXProperty : VisualElement.RotationYProperty));
						break;
					case nameof(VisualElement.InputTransparent):
					case ContextBoundFooterInputTransparent:
						Assert.True(footer.GetIsBound(VisualElement.InputTransparentProperty));
						if (footerBinding == nameof(VisualElement.InputTransparent))
							Assert.Equal(addEmptyChild && emptyChildType is null, footer.InputTransparent);
						break;
					case nameof(VisualElement.BackgroundColor):
						Assert.Equal(Colors.Red, footer.BackgroundColor);
						break;
					case nameof(VisualElement.MinimumHeightRequest):
						Assert.Equal(0d, footer.MinimumHeightRequest);
						break;
					case nameof(VisualElement.WidthRequest):
						Assert.Equal(100d, footer.WidthRequest);
						break;
					case nameof(VisualElement.FlowDirection):
					case RightToLeftFooterFlowDirection:
						Assert.Equal(footerBinding == RightToLeftFooterFlowDirection ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, footer.FlowDirection);
						break;
					case nameof(Layout.Padding):
						Assert.True(Assert.IsAssignableFrom<Layout>(footer).Padding.IsEmpty);
						break;
					case nameof(RowDefinition.HeightProperty):
						Assert.Equal(new GridLength(0), Assert.IsType<Grid>(footer).RowDefinitions[^1].Height);
						break;
					case nameof(View.Margin):
						Assert.True(footer.Margin.IsEmpty);
						break;
				}

				if (footerBinding is MemberBoundFooterClassId or ContextBoundFooterClassId or ContextBoundFooterOpacity or
					ContextBoundFooterAutomationId or ContextBoundFooterBackgroundColor or ContextBoundFooterDescription or ContextBoundFooterZIndex or
					ContextBoundFooterHeadingLevel or ContextBoundFooterTranslationX or
					ContextBoundFooterAnchorX or ContextBoundFooterAnchorY or ContextBoundFooterRotation or
					ContextBoundFooterRotationX or ContextBoundFooterRotationY)
				{
					// The zero-height footer may sit outside the first viewport.
					footer.BindingContext = collectionView.Footer;
					if (footerBinding is ContextBoundFooterClassId or MemberBoundFooterClassId)
						Assert.Equal("footer", footer.ClassId);
					else if (footerBinding == ContextBoundFooterBackgroundColor)
						Assert.Equal(Colors.Red, footer.BackgroundColor);
					else if (footerBinding == ContextBoundFooterDescription)
						Assert.Equal("footer", SemanticProperties.GetDescription(footer));
					else if (footerBinding == ContextBoundFooterZIndex)
						Assert.Equal(1, footer.ZIndex);
					else if (footerBinding == ContextBoundFooterAutomationId)
						Assert.Equal("footer", footer.AutomationId);
					else if (footerBinding == ContextBoundFooterHeadingLevel)
						Assert.Equal(SemanticHeadingLevel.Level1, SemanticProperties.GetHeadingLevel(footer));
					else if (footerBinding == ContextBoundFooterTranslationX)
						Assert.Equal(0d, footer.TranslationX);
					else if (footerBinding == ContextBoundFooterAnchorX)
						Assert.Equal(0.25d, footer.AnchorX);
					else if (footerBinding == ContextBoundFooterAnchorY)
						Assert.Equal(0.25d, footer.AnchorY);
					else if (footerBinding == ContextBoundFooterRotation)
						Assert.Equal((double)collectionView.Footer, footer.Rotation);
					else if (footerBinding is ContextBoundFooterRotationX or ContextBoundFooterRotationY)
					{
						bool rotationX = footerBinding == ContextBoundFooterRotationX;
						footer.BindingContext = 1d;
						Assert.Equal(1d, rotationX ? footer.RotationX : footer.RotationY);
						footer.BindingContext = collectionView.Footer;
						Assert.Equal(0d, rotationX ? footer.RotationX : footer.RotationY);
					}
					else
						Assert.Equal(0.5d, footer.Opacity);
				}
			});
		}

		[Theory]
		[InlineData(nameof(VisualElement.TranslationX), 0d, true)]
		[InlineData(nameof(VisualElement.Scale), 1d, true)]
		[InlineData(nameof(Element.AutomationId), "footer", true)]
		[InlineData(nameof(VisualElement.TranslationX), 0d, false)]
		public async Task VerticalEmptyViewCompatibilitySwitchPreservesFirstAllocation(string property, object footerContext, bool useLegacyAllocation)
		{
			SetupBuilder();
			var empty = new Grid();
			double? firstHeight = null;
			empty.SizeChanged += (_, _) => firstHeight ??= empty.Height;
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = Array.Empty<string>(),
				EmptyView = empty,
				Footer = footerContext,
				FooterTemplate = new DataTemplate(() =>
				{
					var footer = new Grid();
					var bindingProperty = property switch
					{
						nameof(VisualElement.TranslationX) => VisualElement.TranslationXProperty,
						nameof(VisualElement.Scale) => VisualElement.ScaleProperty,
						_ => Element.AutomationIdProperty,
					};
					if (bindingProperty == Element.AutomationIdProperty)
					{
						footer.Add(new Grid());
						footer.Add(new Grid());
					}
					footer.SetBinding(bindingProperty, ".");
					return footer;
				}),
			};

			const string switchName = EmptyViewAdapter.UseLegacyVerticalEmptyViewAllocationSwitch;
			AppContext.TryGetSwitch(switchName, out bool previous);
			AppContext.SetSwitch(switchName, useLegacyAllocation);
			try
			{
				await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async _ =>
				{
					await AssertEventually(() => firstHeight.HasValue);
					if (useLegacyAllocation)
						Assert.InRange(firstHeight.Value, 199d, 201d);
					else
						Assert.Equal(0d, firstHeight.Value);

					await AssertEventually(() => empty.Height is >= 199d and <= 201d);
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		[Theory]
		[InlineData(typeof(Grid), false)]
		[InlineData(typeof(Grid), true)]
		[InlineData(typeof(FooterGridWithHintHeight), false)]
		[InlineData(typeof(ContentView), false)]
		[InlineData(typeof(VerticalStackLayout), false)]
		[InlineData(typeof(HorizontalStackLayout), false)]
		public async Task VerticalEmptyViewWaitsForContextBoundFooterHintOnlyWhenItCanChangeHeight(Type footerType, bool addAutoRow)
		{
			SetupBuilder();
			var empty = new Grid();
			double? firstHeight = null;
			empty.SizeChanged += (_, _) => firstHeight ??= empty.Height;
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = Array.Empty<string>(),
				EmptyView = empty,
				Footer = "footer",
				FooterTemplate = new DataTemplate(() =>
				{
					View footer = footerType == typeof(FooterGridWithHintHeight) ? new FooterGridWithHintHeight()
						: footerType == typeof(ContentView) ? new ContentView()
						: footerType == typeof(VerticalStackLayout) ? new VerticalStackLayout()
						: footerType == typeof(HorizontalStackLayout) ? new HorizontalStackLayout()
						: new Grid();
					if (addAutoRow)
						((Grid)footer).RowDefinitions.Add(new RowDefinition(GridLength.Auto));
					footer.SetBinding(SemanticProperties.HintProperty, ".");
					return footer;
				})
			};

			var unboundFooter = Assert.IsAssignableFrom<View>(collectionView.FooterTemplate.CreateContent());
			Assert.Null(SemanticProperties.GetHint(unboundFooter));
			Assert.Equal(-1d, unboundFooter.HeightRequest);

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				if (footerType != typeof(FooterGridWithHintHeight))
				{
					await AssertEventually(() => firstHeight.HasValue &&
						recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView.Height > 0);
					double expectedHeight = recyclerView.Context.FromPixels(recyclerView.Height);
					Assert.InRange(firstHeight.Value, expectedHeight - 1, expectedHeight + 1);
					return;
				}

				int footerHeight = (int)recyclerView.Context.ToPixels(48);
				int emptyHeight = (int)recyclerView.Context.ToPixels(152);
				await AssertEventually(() =>
				{
					var emptyView = recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView;
					var footer = recyclerView.FindViewHolderForAdapterPosition(1)?.ItemView;
					return emptyView is not null && footer is not null &&
						Math.Abs(emptyView.Height - emptyHeight) <= 2 &&
						Math.Abs(footer.Height - footerHeight) <= 2 &&
						emptyView.Top == recyclerView.PaddingTop && footer.Top == emptyView.Bottom &&
						Math.Abs(footer.Bottom - (recyclerView.Height - recyclerView.PaddingBottom)) <= 2;
				}, timeout: 5000);
				Assert.Equal(0d, firstHeight);
			});
		}

		[Fact]
		public async Task VerticalEmptyViewWaitsForContextBoundFooterMinimumHeight()
		{
			SetupBuilder();
			var empty = new Grid();
			double? firstHeight = null;
			empty.SizeChanged += (_, _) => firstHeight ??= empty.Height;
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = Array.Empty<string>(),
				EmptyView = empty,
				Footer = 48d,
				FooterTemplate = new DataTemplate(() =>
				{
					var footer = new Grid();
					footer.SetBinding(VisualElement.MinimumHeightRequestProperty, new Binding(".") { TargetNullValue = 0d });
					return footer;
				})
			};

			Assert.Equal(0d, Assert.IsType<Grid>(collectionView.FooterTemplate.CreateContent()).MinimumHeightRequest);

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				int emptyHeight = (int)recyclerView.Context.ToPixels(152);
				int footerHeight = (int)recyclerView.Context.ToPixels(48);
				await AssertEventually(() =>
				{
					var emptyView = recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView;
					var footer = recyclerView.FindViewHolderForAdapterPosition(1)?.ItemView;
					return emptyView is not null && footer is not null &&
						Math.Abs(emptyView.Height - emptyHeight) <= 2 &&
						Math.Abs(footer.Height - footerHeight) <= 2 &&
						emptyView.Top == recyclerView.PaddingTop && footer.Top == emptyView.Bottom &&
						Math.Abs(footer.Bottom - (recyclerView.Height - recyclerView.PaddingBottom)) <= 2;
				}, timeout: 5000);
				Assert.Equal(0d, firstHeight);
			});
		}

		[Theory]
		[InlineData(typeof(Grid))]
		[InlineData(typeof(VerticalStackLayout))]
		[InlineData(typeof(HorizontalStackLayout))]
		[InlineData(typeof(ContentView))]
		[InlineData(typeof(ContentView), true)]
		public async Task VerticalEmptyViewWaitsForContextBoundFooterMargin(Type footerType, bool wrapEmptyStack = false)
		{
			SetupBuilder();
			var empty = new Grid();
			double? firstHeight = null;
			empty.SizeChanged += (_, _) => firstHeight ??= empty.Height;
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = Array.Empty<string>(),
				EmptyView = empty,
				Footer = new Thickness(0, 24),
				FooterTemplate = new DataTemplate(() =>
				{
					View footer = footerType == typeof(VerticalStackLayout) ? new VerticalStackLayout()
						: footerType == typeof(HorizontalStackLayout) ? new HorizontalStackLayout()
						: footerType == typeof(ContentView) ? new ContentView { Content = wrapEmptyStack ? new HorizontalStackLayout() : null }
						: new Grid();
					footer.SetBinding(View.MarginProperty, new Binding(".") { TargetNullValue = new Thickness(0) });
					return footer;
				})
			};

			Assert.True(Assert.IsAssignableFrom<View>(collectionView.FooterTemplate.CreateContent()).Margin.IsEmpty);

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				int footerHeight = (int)recyclerView.Context.ToPixels(48);
				int emptyHeight = (int)recyclerView.Context.ToPixels(152);
				await AssertEventually(() =>
				{
					var emptyView = recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView;
					var footer = recyclerView.FindViewHolderForAdapterPosition(1)?.ItemView;
					return emptyView is not null && footer is not null &&
						Math.Abs(emptyView.Height - emptyHeight) <= 2 &&
						Math.Abs(footer.Height - footerHeight) <= 2 &&
						emptyView.Top == recyclerView.PaddingTop && footer.Top == emptyView.Bottom &&
						Math.Abs(footer.Bottom - (recyclerView.Height - recyclerView.PaddingBottom)) <= 2;
				}, timeout: 5000);
				Assert.Equal(0d, firstHeight);
			});
		}

		[Theory]
		[InlineData(typeof(VerticalStackLayout))]
		[InlineData(typeof(FooterStack))]
		[InlineData(typeof(ContentView))]
		[InlineData(typeof(Grid), true)]
		[InlineData(typeof(VerticalStackLayout), true)]
		[InlineData(typeof(HorizontalStackLayout), true)]
		[InlineData(typeof(Grid), true, true)]
		[InlineData(typeof(Grid), false, true)]
		[InlineData(typeof(FooterGrid), false, true)]
		[InlineData(typeof(Grid), false, true, nameof(VisualElement.WidthRequest))]
		[InlineData(typeof(Grid), false, true, nameof(SemanticProperties.DescriptionProperty))]
		[InlineData(typeof(Grid), false, true, null, true)]
		[InlineData(typeof(Grid), false, true, null, true, true)]
		public async Task VerticalEmptyViewWaitsForContextBoundFooterGridRow(Type footerType, bool addEmptySibling = false, bool rowOnRoot = false, string leafBinding = null, bool definitionOnly = false, bool explicitMutableSource = false)
		{
			SetupBuilder();
			GridLength initialRowHeight = GridLength.Auto;
			var empty = new Grid();
			double? firstHeight = null;
			empty.SizeChanged += (_, _) => firstHeight ??= empty.Height;
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = Array.Empty<string>(),
				EmptyView = empty,
				Footer = new RowDefinition { Height = new GridLength(48) },
				FooterTemplate = new DataTemplate(() =>
				{
					var row = new RowDefinition();
					Grid gridWithBoundRow = footerType == typeof(FooterGrid)
						? new FooterGrid { RowDefinitions = { row } }
						: new Grid { RowDefinitions = { row } };
					if (explicitMutableSource)
					{
						var source = new RowDefinition(new GridLength(0));
						row.SetBinding(RowDefinition.HeightProperty, new Binding(nameof(RowDefinition.Height), source: source));
						gridWithBoundRow.BindingContextChanged += (_, _) =>
						{
							if (gridWithBoundRow.BindingContext is RowDefinition context)
								source.Height = context.Height;
						};
					}
					else
					{
						row.SetBinding(RowDefinition.HeightProperty, new Binding(nameof(RowDefinition.Height)) { FallbackValue = new GridLength(0) });
					}
					initialRowHeight = row.Height;
					View footer;
					if (rowOnRoot)
					{
						if (!definitionOnly && footerType != typeof(FooterGrid) && leafBinding is null)
						{
							gridWithBoundRow.Add(new Grid());
							if (addEmptySibling)
								gridWithBoundRow.Add(new Grid());
						}
						footer = gridWithBoundRow;
					}
					else
					{
						footer = footerType == typeof(Grid) ? new Grid()
							: footerType == typeof(ContentView) ? new ContentView { Content = gridWithBoundRow }
							: footerType == typeof(FooterStack) ? new FooterStack()
							: footerType == typeof(HorizontalStackLayout) ? new HorizontalStackLayout()
							: new VerticalStackLayout();
						if (footer is Layout layout)
						{
							if (addEmptySibling)
								layout.Add(new Grid());
							layout.Add(gridWithBoundRow);
						}
					}
					if (leafBinding == nameof(VisualElement.WidthRequest))
						footer.SetBinding(VisualElement.WidthRequestProperty, new Binding(".", source: 100d));
					else if (leafBinding == nameof(SemanticProperties.DescriptionProperty))
						footer.SetBinding(SemanticProperties.DescriptionProperty, new Binding(".", source: "footer"));
					else if (!definitionOnly && rowOnRoot && !addEmptySibling && footerType != typeof(FooterGrid))
						footer.SetBinding(VisualElement.BackgroundProperty, new Binding(".", source: new SolidColorBrush(Colors.Red)));
					else if (!definitionOnly)
						footer.SetBinding(VisualElement.ScaleProperty, new Binding(".", source: 1d));
					return footer;
				})
			};

			var unboundFooter = Assert.IsAssignableFrom<View>(collectionView.FooterTemplate.CreateContent());
			Assert.Equal(new GridLength(0), initialRowHeight);
			if (leafBinding == nameof(VisualElement.WidthRequest))
				Assert.Equal(100d, unboundFooter.WidthRequest);

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				int footerHeight = (int)recyclerView.Context.ToPixels(48);
				int emptyHeight = (int)recyclerView.Context.ToPixels(152);
				await AssertEventually(() =>
				{
					var emptyView = recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView;
					var footer = recyclerView.FindViewHolderForAdapterPosition(1)?.ItemView;
					return emptyView is not null && footer is not null &&
						Math.Abs(emptyView.Height - emptyHeight) <= 2 &&
						Math.Abs(footer.Height - footerHeight) <= 2 &&
						emptyView.Top == recyclerView.PaddingTop && footer.Top == emptyView.Bottom &&
						Math.Abs(footer.Bottom - (recyclerView.Height - recyclerView.PaddingBottom)) <= 2;
				}, timeout: 5000);
				Assert.Equal(0d, firstHeight);
			});
		}

		[Theory]
		[InlineData(typeof(Grid))]
		[InlineData(typeof(ContentView))]
		[InlineData(typeof(FooterContentView))]
		[InlineData(typeof(HorizontalFooterStack))]
		[InlineData(typeof(VerticalStackLayout))]
		public Task VerticalEmptyViewWaitsForFooterHeightFromInheritedIsEnabledTrigger(Type footerType) =>
			AssertVerticalEmptyViewWaitsForInheritedFooterHeight(footerType);

		[Fact]
		public Task VerticalEmptyViewWaitsForOpacityBoundGridFooterHeightFromInheritedIsEnabledTrigger() =>
			AssertVerticalEmptyViewWaitsForInheritedFooterHeight(typeof(Grid), bindOpacity: true);

		[Fact]
		public async Task VerticalEmptyViewDoesNotWaitForUnrelatedTriggerOnDisabledParent()
		{
			SetupBuilder();
			var empty = new Grid();
			double? firstHeight = null;
			empty.SizeChanged += (_, _) => firstHeight ??= empty.Height;
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				IsEnabled = false,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = Array.Empty<string>(),
				FooterTemplate = new DataTemplate(() =>
				{
					var footer = new Grid();
					footer.SetBinding(VisualElement.OpacityProperty, new Binding(".", source: 0.5d));
					footer.Triggers.Add(new Trigger(typeof(Grid))
					{
						Property = VisualElement.TranslationXProperty,
						Value = 1d,
						Setters = { new Setter { Property = VisualElement.HeightRequestProperty, Value = 48d } }
					});
					return footer;
				}),
				EmptyView = empty
			};

			var unboundFooter = Assert.IsType<Grid>(collectionView.FooterTemplate.CreateContent());
			Assert.Equal(0d, unboundFooter.TranslationX);
			Assert.Equal(-1d, unboundFooter.HeightRequest);

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertEventually(() => firstHeight.HasValue && recyclerView.Height > 0);
				var expectedHeight = recyclerView.Context.FromPixels(recyclerView.Height);
				Assert.InRange(firstHeight.Value, expectedHeight - 1, expectedHeight + 1);
			});
		}

		[Theory]
		[InlineData(typeof(FooterContentViewWithDisabledHeight))]
		[InlineData(typeof(FooterGridWithDisabledHeight))]
		[InlineData(typeof(HorizontalFooterStackWithDisabledHeight))]
		[InlineData(typeof(VerticalFooterStackWithDisabledHeight))]
		public Task VerticalEmptyViewWaitsForFooterHeightFromBoundIsEnabledOnDisabledParent(Type footerType) =>
			AssertVerticalEmptyViewWaitsForInheritedFooterHeight(footerType, bindIsEnabled: true);

		[Fact]
		public Task VerticalEmptyViewWaitsForTranslatedHorizontalStackFooterHeightOnDisabledParent() =>
			AssertVerticalEmptyViewWaitsForInheritedFooterHeight(typeof(HorizontalFooterStackWithDisabledHeight));

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task VerticalEmptyViewWaitsForScaledVerticalStackFooterHeightOnDisabledParent(bool addEmptyChild) =>
			AssertVerticalEmptyViewWaitsForInheritedFooterHeight(typeof(VerticalFooterStackWithDisabledHeight), addEmptyChild: addEmptyChild);

		[Fact]
		public Task VerticalEmptyViewWaitsForRotatedGridFooterHeightOnDisabledParent() =>
			AssertVerticalEmptyViewWaitsForInheritedFooterHeight(typeof(FooterGridWithDisabledHeight));

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task VerticalEmptyViewWaitsForCustomGridChildHeightOnDisabledParent(bool addEmptyGridSibling) =>
			AssertVerticalEmptyViewWaitsForInheritedFooterHeight(typeof(Grid), addCustomGridChild: true, addEmptyGridSibling: addEmptyGridSibling);

		[Fact]
		public Task VerticalEmptyViewWaitsForCustomStackChildHeightOnDisabledParent() =>
			AssertVerticalEmptyViewWaitsForInheritedFooterHeight(typeof(ContentView), addCustomStackChild: true);

		[Theory]
		[InlineData(typeof(FooterGridWithDisabledHeight))]
		[InlineData(typeof(FooterContentViewWithDisabledHeight))]
		[InlineData(typeof(HorizontalFooterStackWithDisabledHeight))]
		[InlineData(typeof(VerticalFooterStackWithDisabledHeight))]
		public Task VerticalEmptyViewWaitsForBackgroundBoundFooterHeightOnDisabledParent(Type footerType) =>
			AssertVerticalEmptyViewWaitsForInheritedFooterHeight(footerType, bindBackground: true);

		[Fact]
		public Task VerticalEmptyViewWaitsForFooterHeightFromChildTrigger() =>
			AssertVerticalEmptyViewWaitsForInheritedFooterHeight(typeof(ContentView), triggerOnChild: true);

		async Task AssertVerticalEmptyViewWaitsForInheritedFooterHeight(Type footerType, bool triggerOnChild = false, bool bindBackground = false, bool addEmptyChild = false, bool addCustomGridChild = false, bool addEmptyGridSibling = false, bool bindIsEnabled = false, bool bindOpacity = false, bool addCustomStackChild = false)
		{
			SetupBuilder();
			bool useBoundZeroHeight = footerType == typeof(FooterContentView) || footerType == typeof(HorizontalFooterStack);
			bool useBoundTranslation = footerType == typeof(HorizontalFooterStackWithDisabledHeight);
			bool useBoundScale = footerType == typeof(VerticalFooterStackWithDisabledHeight);
			bool useBoundRotation = footerType == typeof(FooterGridWithDisabledHeight);
			var triggerSetter = useBoundZeroHeight ? VisualElement.MinimumHeightRequestProperty : VisualElement.HeightRequestProperty;
			(bool IsEnabled, double HeightRequest) initialTarget = default;
			var empty = new Grid();
			double? firstHeight = null;
			empty.SizeChanged += (_, _) => firstHeight ??= empty.Height;
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				IsEnabled = false,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = Array.Empty<string>(),
				FooterTemplate = new DataTemplate(() =>
				{
					View footer = footerType == typeof(HorizontalFooterStack) ? new HorizontalFooterStack()
						: useBoundTranslation ? new HorizontalFooterStackWithDisabledHeight()
						: useBoundScale ? new VerticalFooterStackWithDisabledHeight()
						: useBoundRotation ? new FooterGridWithDisabledHeight()
						: footerType == typeof(FooterContentView) ? new FooterContentView()
						: footerType == typeof(FooterContentViewWithDisabledHeight) ? new FooterContentViewWithDisabledHeight()
						: footerType == typeof(VerticalStackLayout) ? new VerticalStackLayout()
						: footerType == typeof(Grid) ? new Grid()
						: new ContentView();
					if (addEmptyChild)
						((VerticalFooterStackWithDisabledHeight)footer).Add(new Grid());
					View triggerTarget = footer;
					if (triggerOnChild)
					{
						triggerTarget = new Grid();
						((ContentView)footer).Content = triggerTarget;
					}
					else if (addCustomGridChild)
					{
						triggerTarget = new FooterGridWithDisabledHeight();
						var grid = (Grid)footer;
						if (addEmptyGridSibling)
							grid.Add(new Grid());
						grid.Add(triggerTarget);
					}
					else if (addCustomStackChild)
					{
						triggerTarget = new HorizontalFooterStackWithDisabledHeight();
						((ContentView)footer).Content = triggerTarget;
					}
					if (!bindBackground && !bindIsEnabled && !useBoundTranslation && !useBoundScale &&
						!useBoundRotation && !addCustomGridChild && !addCustomStackChild)
					{
						triggerTarget.Triggers.Add(new Trigger(triggerTarget.GetType())
						{
							Property = VisualElement.IsEnabledProperty,
							Value = false,
							Setters = { new Setter { Property = triggerSetter, Value = 48d } }
						});
					}
					if (bindBackground)
						footer.SetBinding(VisualElement.BackgroundProperty, new Binding(".", source: new SolidColorBrush(Colors.Red)));
					else if (bindIsEnabled)
						footer.SetBinding(VisualElement.IsEnabledProperty, new Binding(".", source: true));
					else if (footerType == typeof(VerticalStackLayout) || useBoundScale || addCustomGridChild)
						footer.SetBinding(VisualElement.ScaleProperty, new Binding(".", source: 1d));
					else if (useBoundZeroHeight)
						footer.SetBinding(VisualElement.HeightRequestProperty, new Binding(".", source: 0d));
					else if (useBoundRotation)
						footer.SetBinding(VisualElement.RotationProperty, new Binding(".", source: 0d));
					else if ((footerType == typeof(Grid) && !bindOpacity) || useBoundTranslation)
						footer.SetBinding(VisualElement.TranslationXProperty, new Binding(".", source: 0d));
					else
						footer.SetBinding(VisualElement.OpacityProperty, new Binding(".", source: 0.5d));
					initialTarget = (triggerTarget.IsEnabled, triggerTarget.HeightRequest);
					return footer;
				}),
				EmptyView = empty
			};

			var unboundFooter = Assert.IsAssignableFrom<View>(collectionView.FooterTemplate.CreateContent());
			Assert.True(unboundFooter.IsEnabled);
			if (triggerOnChild || addCustomGridChild || addCustomStackChild)
				Assert.True(initialTarget.IsEnabled);
			Assert.Equal(useBoundZeroHeight ? 0d : -1d, initialTarget.HeightRequest);
			if (useBoundZeroHeight)
				Assert.Equal(-1d, unboundFooter.MinimumHeightRequest);

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				int footerHeight = (int)recyclerView.Context.ToPixels(48);
				int emptyHeight = (int)recyclerView.Context.ToPixels(152);
				await AssertEventually(() =>
				{
					var emptyView = recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView;
					var footer = recyclerView.FindViewHolderForAdapterPosition(1)?.ItemView;
					return emptyView is not null && footer is not null &&
						Math.Abs(emptyView.Height - emptyHeight) <= 2 &&
						Math.Abs(footer.Height - footerHeight) <= 2 &&
						emptyView.Top == recyclerView.PaddingTop && footer.Top == emptyView.Bottom &&
						Math.Abs(footer.Bottom - (recyclerView.Height - recyclerView.PaddingBottom)) <= 2;
				}, timeout: 5000);
				Assert.Equal(0d, firstHeight);
				var footerHolder = Assert.IsType<TemplatedItemViewHolder>(recyclerView.FindViewHolderForAdapterPosition(1));
				var realizedFooter = Assert.IsAssignableFrom<View>(footerHolder.View);
				Assert.False(realizedFooter.IsEnabled);
				Assert.Equal(bindIsEnabled, realizedFooter.GetIsBound(VisualElement.IsEnabledProperty));
				if (triggerOnChild)
				{
					Assert.Equal(-1d, realizedFooter.HeightRequest);
					var child = Assert.IsType<Grid>(Assert.IsType<ContentView>(realizedFooter).Content);
					Assert.False(child.IsEnabled);
					Assert.Equal(48d, child.HeightRequest);
				}
				else if (addCustomGridChild)
				{
					Assert.Equal(-1d, realizedFooter.HeightRequest);
					var child = Assert.IsType<FooterGridWithDisabledHeight>(Assert.IsType<Grid>(realizedFooter)[addEmptyGridSibling ? 1 : 0]);
					Assert.False(child.IsEnabled);
					Assert.Equal(48d, child.HeightRequest);
				}
				else if (addCustomStackChild)
				{
					Assert.Equal(-1d, realizedFooter.HeightRequest);
					Assert.Equal(0.5d, realizedFooter.Opacity);
					var child = Assert.IsType<HorizontalFooterStackWithDisabledHeight>(Assert.IsType<ContentView>(realizedFooter).Content);
					Assert.False(child.IsEnabled);
					Assert.Equal(48d, child.HeightRequest);
				}
				else if (useBoundZeroHeight)
				{
					Assert.Equal(0d, realizedFooter.HeightRequest);
					Assert.Equal(48d, realizedFooter.MinimumHeightRequest);
				}
				else
				{
					Assert.Equal(48d, realizedFooter.HeightRequest);
				}
			});
		}

		sealed class FooterGrid : Grid
		{
		}

		sealed class FooterGridWithHintHeight : Grid
		{
			protected override void OnPropertyChanged(string propertyName = null)
			{
				base.OnPropertyChanged(propertyName);
				if (propertyName == SemanticProperties.HintProperty.PropertyName && SemanticProperties.GetHint(this) == "footer")
					HeightRequest = 48;
			}
		}

		sealed class FooterGridWithDisabledHeight : Grid
		{
			protected override void OnPropertyChanged(string propertyName = null)
			{
				base.OnPropertyChanged(propertyName);
				if (propertyName == nameof(IsEnabled) && !IsEnabled)
					HeightRequest = 48;
			}
		}

		sealed class HorizontalFooterStack : HorizontalStackLayout
		{
		}

		sealed class HorizontalFooterStackWithDisabledHeight : HorizontalStackLayout
		{
			protected override void OnPropertyChanged(string propertyName = null)
			{
				base.OnPropertyChanged(propertyName);
				if (propertyName == nameof(IsEnabled) && !IsEnabled)
					HeightRequest = 48;
			}
		}

		sealed class FooterContentView : ContentView
		{
		}

		sealed class FooterContentViewWithDisabledHeight : ContentView
		{
			protected override void OnPropertyChanged(string propertyName = null)
			{
				base.OnPropertyChanged(propertyName);
				if (propertyName == nameof(IsEnabled) && !IsEnabled)
					HeightRequest = 48;
			}
		}

		sealed class FooterStack : VerticalStackLayout
		{
		}

		sealed class VerticalFooterStackWithDisabledHeight : VerticalStackLayout
		{
			protected override void OnPropertyChanged(string propertyName = null)
			{
				base.OnPropertyChanged(propertyName);
				if (propertyName == nameof(IsEnabled) && !IsEnabled)
					HeightRequest = 48;
			}
		}

		[Theory]
		[InlineData(false, false, null)]
		[InlineData(true, false, null)]
		[InlineData(true, false, null, true)]
		[InlineData(true, false, null, false, null, FooterTriggerMode.Setter, false, FooterDisabledState.PaintOnly)]
		[InlineData(true, false, null, false, null, FooterTriggerMode.Setter, false, FooterDisabledState.PaintOnlyOpacity)]
		[InlineData(true, false, typeof(VerticalStackLayout), false, null, FooterTriggerMode.Setter, false, FooterDisabledState.PaintOnly)]
		[InlineData(true, false, typeof(HorizontalStackLayout), false, null, FooterTriggerMode.Setter, false, FooterDisabledState.PaintOnly)]
		[InlineData(true, false, null, false, null, FooterTriggerMode.Setter, true)]
		[InlineData(true, false, null, false, null, FooterTriggerMode.Setter, true, FooterDisabledState.PaintOnly)]
		[InlineData(true, false, null, false, null, FooterTriggerMode.Setter, true, FooterDisabledState.ClearsNormalHeightCap)]
		[InlineData(true, false, typeof(FooterGrid))]
		[InlineData(true, false, typeof(HorizontalStackLayout))]
		[InlineData(false, true, null)]
		[InlineData(false, false, typeof(VerticalStackLayout))]
		[InlineData(false, false, typeof(FooterStack))]
		[InlineData(false, false, typeof(FooterGrid))]
		[InlineData(false, false, typeof(ContentView))]
		[InlineData(false, false, typeof(FooterContentView))]
		[InlineData(false, false, null, true)]
		[InlineData(false, false, typeof(HorizontalStackLayout), true)]
		[InlineData(false, false, typeof(VerticalStackLayout), true)]
		[InlineData(false, false, typeof(ContentView), true)]
		[InlineData(false, false, null, false, nameof(VisualElement.IsEnabled))]
		[InlineData(false, false, null, false, nameof(VisualElement.Opacity))]
		[InlineData(false, false, null, false, nameof(VisualElement.Opacity), FooterTriggerMode.EnterAction)]
		[InlineData(false, false, null, false, nameof(VisualElement.Opacity), FooterTriggerMode.ExitAction)]
		[InlineData(false, false, null, false, nameof(VisualElement.ZIndex))]
		[InlineData(false, false, null, false, nameof(VisualElement.ZIndex), FooterTriggerMode.Setter, false, FooterDisabledState.PaintOnly)]
		[InlineData(false, false, null, false, nameof(Element.AutomationId))]
		[InlineData(false, false, typeof(ContentView), false, nameof(Element.AutomationId))]
		[InlineData(false, false, typeof(VerticalStackLayout), false, nameof(VisualElement.TranslationX))]
		[InlineData(false, false, typeof(HorizontalStackLayout), false, nameof(VisualElement.TranslationX))]
		public async Task VerticalEmptyViewWaitsForContextBoundFooterHeight(bool useVisualState, bool useRelativeSource, Type footerType, bool useDescendant = false, string triggerProperty = null, FooterTriggerMode triggerMode = FooterTriggerMode.Setter, bool inheritDisabled = false, FooterDisabledState disabledState = FooterDisabledState.SetsHeight)
		{
			SetupBuilder();
			bool useExitAction = triggerMode == FooterTriggerMode.ExitAction;
			bool useOpacity = triggerProperty == nameof(VisualElement.Opacity);
			bool useZIndex = triggerProperty == nameof(VisualElement.ZIndex);
			bool useAutomationId = triggerProperty == nameof(Element.AutomationId);
			bool useTranslationX = triggerProperty == nameof(VisualElement.TranslationX);
			bool useContentViewAutomationId = useAutomationId && footerType == typeof(ContentView);
			bool normalConstrainsHeight = disabledState == FooterDisabledState.ClearsNormalHeightCap;
			bool paintOnly = disabledState is FooterDisabledState.PaintOnly or FooterDisabledState.PaintOnlyOpacity;
			bool bindPaintOnlyIsEnabled = useVisualState && !inheritDisabled && paintOnly;
			(bool IsEnabled, double HeightRequest, double MaximumHeightRequest) initialSizing = default;
			var empty = new Grid();
			double? firstHeight = null;
			empty.SizeChanged += (_, _) => firstHeight ??= empty.Height;
			var model = new FooterLayout(48, false);
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				IsEnabled = !inheritDisabled,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = Array.Empty<string>(),
				BindingContext = useRelativeSource ? model : null,
				Footer = useRelativeSource || inheritDisabled ? null
					: useAutomationId ? "footer"
					: useTranslationX ? 1d
					: bindPaintOnlyIsEnabled ? false
					: useOpacity ? (object)(useExitAction ? 1d : 0.5d)
					: useZIndex ? (object)1 : model,
				FooterTemplate = new DataTemplate(() =>
				{
					View footer = footerType == typeof(ContentView) ? new ContentView()
						: footerType == typeof(FooterContentView) ? new FooterContentView()
						: footerType == typeof(VerticalStackLayout) ? new VerticalStackLayout()
						: footerType == typeof(FooterStack) ? new FooterStack()
						: footerType == typeof(HorizontalStackLayout) ? new HorizontalStackLayout()
						: footerType == typeof(FooterGrid) ? new FooterGrid()
						: new Grid();
					var sizingView = footer;
					if (useDescendant)
					{
						sizingView = new Grid();
						if (footer is ContentView contentView)
							contentView.Content = sizingView;
						else
							((Layout)footer).Add(sizingView);
					}

					if (useVisualState)
					{
						var normal = new VisualState { Name = VisualStateManager.CommonStates.Normal };
						if (normalConstrainsHeight)
						{
							((Grid)sizingView).Add(new BoxView { HeightRequest = 48 });
							normal.Setters.Add(new Setter { Property = VisualElement.MaximumHeightRequestProperty, Value = 0d });
						}

						VisualStateManager.SetVisualStateGroups(sizingView, new VisualStateGroupList
						{
							new VisualStateGroup
							{
								States =
								{
									normal,
									new VisualState
									{
										Name = VisualStateManager.CommonStates.Disabled,
										Setters =
										{
											disabledState switch
											{
												FooterDisabledState.SetsHeight => new Setter { Property = VisualElement.HeightRequestProperty, Value = 48d },
												FooterDisabledState.PaintOnlyOpacity => new Setter { Property = VisualElement.OpacityProperty, Value = 0.5d },
												_ => new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Red }
											}
										}
									}
								}
							}
						});
						if (inheritDisabled)
							footer.SetBinding(VisualElement.OpacityProperty, new Binding(".", source: 0.5d));
						else if (bindPaintOnlyIsEnabled)
							footer.SetBinding(VisualElement.IsEnabledProperty, new Binding(".") { TargetNullValue = true });
						else
							footer.SetBinding(VisualElement.IsEnabledProperty, new Binding(nameof(FooterLayout.IsEnabled)) { FallbackValue = true });
					}
					else if (useAutomationId)
					{
						footer.Triggers.Add(new Trigger(useContentViewAutomationId ? typeof(ContentView) : typeof(Grid))
						{
							Property = Element.AutomationIdProperty,
							Value = "footer",
							Setters =
							{
								useContentViewAutomationId
									? new Setter { Property = VisualElement.HeightRequestProperty, Value = 48d }
									: new Setter { Property = VisualElement.IsEnabledProperty, Value = false }
							}
						});
						if (!useContentViewAutomationId)
						{
							footer.Triggers.Add(new Trigger(typeof(Grid))
							{
								Property = VisualElement.IsEnabledProperty,
								Value = false,
								Setters = { new Setter { Property = VisualElement.HeightRequestProperty, Value = 48d } }
							});
						}
						footer.SetBinding(Element.AutomationIdProperty, ".");
					}
					else if (useTranslationX)
					{
						footer.Triggers.Add(new Trigger(footer.GetType())
						{
							Property = VisualElement.TranslationXProperty,
							Value = 1d,
							Setters = { new Setter { Property = VisualElement.HeightRequestProperty, Value = 48d } }
						});
						footer.SetBinding(VisualElement.TranslationXProperty, new Binding(".") { TargetNullValue = 0d });
					}
					else if (triggerProperty is not null)
					{
						var property = useOpacity ? VisualElement.OpacityProperty : useZIndex ? VisualElement.ZIndexProperty : VisualElement.IsEnabledProperty;
						var trigger = new Trigger(typeof(Grid))
						{
							Property = property,
							Value = useOpacity ? (object)0.5d : useZIndex ? (object)1 : false
						};
						if (useExitAction)
							trigger.ExitActions.Add(new SetFooterHeightAction());
						else if (triggerMode == FooterTriggerMode.EnterAction)
							trigger.EnterActions.Add(new SetFooterHeightAction());
						else
							trigger.Setters.Add(disabledState == FooterDisabledState.PaintOnly
								? new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Red }
								: new Setter { Property = VisualElement.HeightRequestProperty, Value = 48d });
						footer.Triggers.Add(trigger);
						footer.SetBinding(property, useOpacity
							? new Binding(".") { TargetNullValue = useExitAction ? 0.5d : 1d }
							: useZIndex ? new Binding(".") { TargetNullValue = 0 }
							: new Binding(nameof(FooterLayout.IsEnabled)) { FallbackValue = true });
					}
					else
					{
						var binding = useRelativeSource
							? new Binding($"{nameof(BindableObject.BindingContext)}.{nameof(FooterLayout.Height)}",
								source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(CollectionView)))
							: new Binding(nameof(FooterLayout.Height));
						binding.FallbackValue = 0d;
						if (footerType == typeof(FooterStack) || (useDescendant && footerType == typeof(VerticalStackLayout)))
							footer.SetBinding(Element.AutomationIdProperty, new Binding(".", source: "footer"));
						else if (useDescendant)
							footer.SetBinding(VisualElement.OpacityProperty, new Binding(".", source: 0.5d));
						sizingView.SetBinding(VisualElement.HeightRequestProperty, binding);
					}
					initialSizing = (sizingView.IsEnabled, sizingView.HeightRequest, sizingView.MaximumHeightRequest);
					return footer;
				}),
				EmptyView = empty
			};

			var unboundFooter = Assert.IsAssignableFrom<View>(collectionView.FooterTemplate.CreateContent());
			if (useVisualState)
			{
				Assert.True(unboundFooter.IsEnabled);
				Assert.True(initialSizing.IsEnabled);
				Assert.Equal(-1d, initialSizing.HeightRequest);
				if (normalConstrainsHeight)
					Assert.Equal(0d, initialSizing.MaximumHeightRequest);
			}
			else if (useAutomationId)
			{
				Assert.Null(unboundFooter.AutomationId);
				Assert.True(unboundFooter.IsEnabled);
				Assert.Equal(-1d, unboundFooter.HeightRequest);
			}
			else if (useTranslationX)
			{
				Assert.Equal(0d, unboundFooter.TranslationX);
				Assert.Equal(-1d, unboundFooter.HeightRequest);
			}
			else if (triggerProperty is not null)
			{
				if (useOpacity)
					Assert.Equal(useExitAction ? 0.5d : 1d, unboundFooter.Opacity);
				else if (useZIndex)
					Assert.Equal(0, unboundFooter.ZIndex);
				else
					Assert.True(unboundFooter.IsEnabled);
				Assert.Equal(-1d, unboundFooter.HeightRequest);
			}
			else
				Assert.Equal(0d, initialSizing.HeightRequest);

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				if (paintOnly)
				{
					await AssertEventually(() => firstHeight.HasValue &&
						recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView.Height == recyclerView.Height);
					Assert.InRange(firstHeight.Value, 199d, 201d);
					if (bindPaintOnlyIsEnabled)
					{
						var footer = Assert.IsAssignableFrom<Layout>(collectionView.FooterTemplate.CreateContent());
						footer.BindingContext = collectionView.Footer;
						Assert.False(footer.IsEnabled);
						if (disabledState == FooterDisabledState.PaintOnlyOpacity)
							Assert.Equal(0.5d, footer.Opacity);
						else
							Assert.Equal(Colors.Red, footer.BackgroundColor);
					}
					return;
				}

				int footerHeight = (int)recyclerView.Context.ToPixels(48);
				int emptyHeight = (int)recyclerView.Context.ToPixels(152);
				await AssertEventually(() =>
				{
					var emptyView = recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView;
					var footer = recyclerView.FindViewHolderForAdapterPosition(1)?.ItemView;
					return emptyView is not null && footer is not null &&
						Math.Abs(emptyView.Height - emptyHeight) <= 2 &&
						Math.Abs(footer.Height - footerHeight) <= 2 &&
						emptyView.Top == recyclerView.PaddingTop && footer.Top == emptyView.Bottom &&
						Math.Abs(footer.Bottom - (recyclerView.Height - recyclerView.PaddingBottom)) <= 2;
				}, timeout: 5000);
				Assert.Equal(0d, firstHeight);
				if (useTranslationX)
				{
					var holder = Assert.IsType<TemplatedItemViewHolder>(recyclerView.FindViewHolderForAdapterPosition(1));
					Assert.Equal(1d, holder.View.TranslationX);
					Assert.Equal(48d, holder.View.HeightRequest);
				}
				else if (useAutomationId)
				{
					var holder = Assert.IsType<TemplatedItemViewHolder>(recyclerView.FindViewHolderForAdapterPosition(1));
					Assert.Equal("footer", holder.View.AutomationId);
					Assert.Equal(useContentViewAutomationId, holder.View.IsEnabled);
					Assert.Equal(48d, holder.View.HeightRequest);
				}
				else if (inheritDisabled)
				{
					var holder = Assert.IsType<TemplatedItemViewHolder>(recyclerView.FindViewHolderForAdapterPosition(1));
					Assert.False(holder.View.IsEnabled);
					Assert.False(holder.View.GetIsBound(VisualElement.IsEnabledProperty));
					if (normalConstrainsHeight)
						Assert.Equal(double.PositiveInfinity, holder.View.MaximumHeightRequest);
				}
			});
		}

		sealed record FooterLayout(double Height, bool IsEnabled);

		public enum FooterDisabledState
		{
			SetsHeight,
			PaintOnly,
			ClearsNormalHeightCap,
			PaintOnlyOpacity
		}

		public enum FooterTriggerMode
		{
			Setter,
			EnterAction,
			ExitAction
		}

		sealed class SetFooterHeightAction : TriggerAction<Grid>
		{
			protected override void Invoke(Grid sender) => sender.HeightRequest = 48;
		}

		sealed class EmptyViewSideTemplateSelector(DataTemplate template) : DataTemplateSelector
		{
			protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => template;
		}

		[Theory]
		[InlineData(false, true, 1, 0)]
		[InlineData(true, true, 1, 0)]
		[InlineData(true, false, 1, 0)]
		[InlineData(true, true, 2, 0)]
		[InlineData(true, true, 0, 1)]
		public async Task HorizontalEmptyViewTracksHeaderAndFooterInConcatAdapter(bool isolateViewTypes, bool hasEmptyView, int prefixItems, int suffixItems)
		{
			SetupBuilder();
			var layout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal) { ItemSpacing = 12 };
			var footer = new Grid { WidthRequest = 65, HeightRequest = 50 };
			var collection = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = layout,
				EmptyView = hasEmptyView ? new Grid() : null
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				var recycler = handler.PlatformView;
				var original = recycler.GetAdapter();
				using var adapter = new EmptyViewAdapter(collection)
				{
					Header = new Grid { WidthRequest = 45, HeightRequest = 35 },
					Footer = footer,
					EmptyView = new Grid()
				};
				using var prefix = new ZeroWidthAdapter(prefixItems);
				using var suffix = new ZeroWidthAdapter(suffixItems);
				using var configBuilder = new ConcatAdapter.Config.Builder();
				using var config = configBuilder.SetIsolateViewTypes(isolateViewTypes).Build();
				using var concat = new ConcatAdapter(config, prefix, adapter, suffix);
				recycler.SetAdapter(concat);
				try
				{
					await AssertLayout(65);
					layout.ItemSpacing = 24;
					await AssertLayout(65);
					footer.WidthRequest = 80;
					await AssertLayout(80);
				}
				finally
				{
					recycler.SetAdapter(original);
				}

				Task AssertLayout(double footerWidth) => AssertEventually(() =>
				{
					int gap = 2 * (int)recycler.Context.ToPixels(layout.ItemSpacing / 2);
					var header = recycler.FindViewHolderForAdapterPosition(prefixItems)?.ItemView;
					var empty = recycler.FindViewHolderForAdapterPosition(prefixItems + 1)?.ItemView;
					var nativeFooter = recycler.FindViewHolderForAdapterPosition(prefixItems + 2)?.ItemView;
					int gapCount = 2 + (prefixItems > 0 ? 1 : 0) + (suffixItems > 0 ? 1 : 0);
					int viewportRight = recycler.Width - recycler.PaddingRight;
					int expectedRight = viewportRight - suffixItems * gap;
					return header is not null && empty is not null && nativeFooter is not null && empty.Width > 0 &&
						Math.Abs(header.Width - recycler.Context.ToPixels(45)) <= 2 &&
						Math.Abs(nativeFooter.Width - recycler.Context.ToPixels(footerWidth)) <= 2 &&
						Math.Abs(empty.Width - (viewportRight - recycler.PaddingLeft - header.Width - nativeFooter.Width - gapCount * gap)) <= 2 &&
						empty.Left == header.Right + gap &&
						nativeFooter.Left == empty.Right + gap &&
						(prefixItems > 1 || (Math.Abs(nativeFooter.Right - expectedRight) <= 2 &&
							!recycler.CanScrollHorizontally(-1) && !recycler.CanScrollHorizontally(1)));
				});
			});
		}

		sealed class ZeroWidthAdapter(int itemCount) : RecyclerView.Adapter
		{
			public override int ItemCount => itemCount;

			public override RecyclerView.ViewHolder OnCreateViewHolder(global::Android.Views.ViewGroup parent, int viewType) =>
				new SimpleViewHolder(new global::Android.Views.View(parent.Context)
				{
					LayoutParameters = new RecyclerView.LayoutParams(0, 1)
				}, null);

			public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
			{
			}
		}

		static Task AssertVerticalEmptyViewLayout(RecyclerView recyclerView) =>
			AssertEventually(() =>
			{
				if (recyclerView.GetLayoutManager() is not LinearLayoutManager { Orientation: LinearLayoutManager.Vertical })
					return false;

				var header = recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView;
				var empty = recyclerView.FindViewHolderForAdapterPosition(1)?.ItemView;
				var footer = recyclerView.FindViewHolderForAdapterPosition(2)?.ItemView;
				if (header is null || empty is null || footer is null)
					return false;

				return Math.Abs(header.Height - (int)recyclerView.Context.ToPixels(40)) <= 2 &&
					Math.Abs(footer.Height - (int)recyclerView.Context.ToPixels(48)) <= 2 &&
					header.Top == recyclerView.PaddingTop &&
					empty.Top == header.Bottom && empty.Height > 0 &&
					footer.Top == empty.Bottom &&
					Math.Abs(footer.Bottom - (recyclerView.Height - recyclerView.PaddingBottom)) <= 2 &&
					!recyclerView.CanScrollVertically(-1) && !recyclerView.CanScrollVertically(1);
			}, timeout: 5000, message: "The EmptyView and header/footer did not fit inside the vertical viewport.");

		[Theory]
		[InlineData(false, false, false, false)]
		[InlineData(true, false, false, false)]
		[InlineData(false, true, false, false)]
		[InlineData(true, true, false, false)]
		[InlineData(false, false, true, false)]
		[InlineData(true, true, true, false)]
		[InlineData(false, true, false, true)]
		[InlineData(true, true, true, true)]
		public async Task HorizontalEmptyViewFitsWithProtectedSideHelpers(bool gridLayout, bool useCustomBinding, bool useCustomViewTypes, bool useCustomSideHolders)
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = CreateEmptyViewTestLayout(gridLayout, ItemsLayoutOrientation.Horizontal, 12),
				Header = useCustomBinding ? 45d : new Grid { WidthRequest = 45, HeightRequest = 35 },
				HeaderTemplate = useCustomBinding ? CreateWidthRequestTemplate() : null,
				Footer = "Footer",
				EmptyView = new Grid()
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 12);
				var originalAdapter = Assert.IsType<EmptyViewAdapter>(recyclerView.GetAdapter());
				using var adapter = new ProtectedSideHelpersEmptyViewAdapter(collectionView, useCustomViewTypes, useCustomSideHolders);
				recyclerView.SetAdapter(adapter);
				try
				{
					await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 12);
					Assert.InRange(Math.Abs(recyclerView.FindViewHolderForAdapterPosition(0).ItemView.Width -
						(int)recyclerView.Context.ToPixels(useCustomBinding ? 60 : 45)), 0, 2);
					Assert.True(recyclerView.FindViewHolderForAdapterPosition(2).ItemView.Width > 0);

					if (useCustomSideHolders)
					{
						var header = Assert.IsType<TemplatedItemViewHolder>(recyclerView.FindViewHolderForAdapterPosition(0));
						var footer = Assert.IsType<TextView>(recyclerView.FindViewHolderForAdapterPosition(2).ItemView);
						header.View.WidthRequest = 72;
						footer.SetMinimumWidth((int)recyclerView.Context.ToPixels(90));
						await AssertEventually(() =>
							header.ItemView.Width == (int)recyclerView.Context.ToPixels(72) &&
							footer.Width == (int)recyclerView.Context.ToPixels(90));
						await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 12);

						recyclerView.SwapAdapter(originalAdapter, true);
						adapter.Footer = collectionView.Footer;
						recyclerView.SwapAdapter(adapter, true);
						await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 12);
						Assert.Same(footer, recyclerView.FindViewHolderForAdapterPosition(2).ItemView);
					}

					if (useCustomBinding)
					{
						adapter.Header = 65d;
						adapter.NotifyItemChanged(0);
						await AssertEventually(() =>
							recyclerView.FindViewHolderForAdapterPosition(0) is { } header &&
							Math.Abs(header.ItemView.Width - (int)recyclerView.Context.ToPixels(80)) <= 2);
						await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 12);
					}

					if (collectionView.ItemsLayout is GridItemsLayout grid)
						grid.HorizontalItemSpacing = 24;
					else
						((LinearItemsLayout)collectionView.ItemsLayout).ItemSpacing = 24;
					await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 24);
				}
				finally
				{
					recyclerView.SetAdapter(originalAdapter);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HorizontalEmptyViewFitsWhenHeaderAndFooterShareAViewType(bool gridLayout)
		{
			SetupBuilder();
			var template = CreateWidthRequestTemplate();
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = CreateEmptyViewTestLayout(gridLayout, ItemsLayoutOrientation.Horizontal, 0),
				Header = 45d,
				Footer = 65d,
				HeaderTemplate = template,
				FooterTemplate = template,
				EmptyView = new Grid()
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				var originalAdapter = recyclerView.GetAdapter();
				using var adapter = new SharedSideViewTypeEmptyViewAdapter(collectionView);
				recyclerView.SetAdapter(adapter);
				try
				{
					await AssertHorizontalEmptyViewLayout(recyclerView, true, true, 0);
					Assert.InRange(Math.Abs(recyclerView.FindViewHolderForAdapterPosition(0).ItemView.Width -
						(int)recyclerView.Context.ToPixels(45)), 0, 2);
					Assert.InRange(Math.Abs(recyclerView.FindViewHolderForAdapterPosition(2).ItemView.Width -
						(int)recyclerView.Context.ToPixels(65)), 0, 2);
				}
				finally
				{
					recyclerView.SetAdapter(originalAdapter);
				}
			});
		}

		sealed class SharedSideViewTypeEmptyViewAdapter : EmptyViewAdapter
		{
			const int SideViewType = -1000;

			internal SharedSideViewTypeEmptyViewAdapter(CollectionView collectionView) : base(collectionView)
			{
				Header = collectionView.Header;
				Footer = collectionView.Footer;
				HeaderTemplate = collectionView.HeaderTemplate;
				FooterTemplate = collectionView.FooterTemplate;
				EmptyView = collectionView.EmptyView;
			}

			public override int GetItemViewType(int position) =>
				position is 0 or 2 ? SideViewType : base.GetItemViewType(position);

			public override RecyclerView.ViewHolder OnCreateViewHolder(global::Android.Views.ViewGroup parent, int viewType) =>
				viewType == SideViewType
					? CreateHeaderFooterViewHolder(Header, HeaderTemplate, parent.Context)
					: base.OnCreateViewHolder(parent, viewType);
		}

		sealed class ProtectedSideHelpersEmptyViewAdapter : EmptyViewAdapter
		{
			readonly bool _useCustomViewTypes;
			readonly bool _useCustomSideHolders;

			internal ProtectedSideHelpersEmptyViewAdapter(CollectionView collectionView, bool useCustomViewTypes, bool useCustomSideHolders) : base(collectionView)
			{
				_useCustomViewTypes = useCustomViewTypes;
				_useCustomSideHolders = useCustomSideHolders;
				Header = collectionView.Header;
				HeaderTemplate = collectionView.HeaderTemplate;
				Footer = collectionView.Footer;
				EmptyView = collectionView.EmptyView;
			}

			public override int GetItemViewType(int position)
			{
				if (_useCustomSideHolders && position == 2)
					return -1000;
				int viewType = base.GetItemViewType(position);
				return _useCustomViewTypes && (position is 0 or 2) ? viewType - 1000 : viewType;
			}

			public override RecyclerView.ViewHolder OnCreateViewHolder(global::Android.Views.ViewGroup parent, int viewType)
			{
				if (viewType == GetItemViewType(0))
					return _useCustomSideHolders
						? new TemplatedItemViewHolder(new ItemContentView(parent.Context), HeaderTemplate, isSelectionEnabled: false)
						: CreateHeaderFooterViewHolder(Header, HeaderTemplate, parent.Context);
				if (viewType == GetItemViewType(2))
					return _useCustomSideHolders
						? new SimpleViewHolder(new TextView(parent.Context) { Text = (string)Footer }, null)
						: CreateHeaderFooterViewHolder(Footer, FooterTemplate, parent.Context);
				return base.OnCreateViewHolder(parent, viewType);
			}

			public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
			{
				if (position == 0 && holder is TemplatedItemViewHolder templated)
				{
					BindTemplatedItemViewHolder(templated, (double)Header + 15);
					return;
				}

				base.OnBindViewHolder(holder, position);
			}

			public override void OnViewAttachedToWindow(global::Java.Lang.Object holder)
			{
				// A derived adapter could previously replace the inherited no-op.
			}

			public override void OnAttachedToRecyclerView(RecyclerView recyclerView)
			{
				// A derived adapter could previously replace the inherited no-op.
			}
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Horizontal, false, false)]
		[InlineData(ItemsLayoutOrientation.Horizontal, false, true)]
		[InlineData(ItemsLayoutOrientation.Vertical, false, false)]
		[InlineData(ItemsLayoutOrientation.Vertical, true, false)]
		[InlineData(ItemsLayoutOrientation.Vertical, true, true)]
		public async Task EmptyViewRecoversCustomSideSizeAfterSameSizeRebind(ItemsLayoutOrientation orientation, bool useFooter, bool useProtectedFactory)
		{
			SetupBuilder();
			bool vertical = orientation == ItemsLayoutOrientation.Vertical;
			var side = new HeaderFooterSize(45);
			var sideTemplate = new DataTemplate(() =>
			{
				var view = new Grid();
				view.SetBinding(vertical ? VisualElement.HeightRequestProperty : VisualElement.WidthRequestProperty,
					new Binding(nameof(HeaderFooterSize.Size)) { FallbackValue = 0d });
				return view;
			});
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = new LinearItemsLayout(orientation),
				Header = useFooter ? null : side,
				HeaderTemplate = useFooter ? null : sideTemplate,
				Footer = useFooter ? side : null,
				FooterTemplate = useFooter ? sideTemplate : null,
				EmptyView = new Grid()
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				var originalAdapter = recyclerView.GetAdapter();
				var originalAnimator = recyclerView.GetItemAnimator();
				using var adapter = new ReusableCustomSideAdapter(collectionView, useProtectedFactory)
				{
					Header = collectionView.Header,
					HeaderTemplate = collectionView.HeaderTemplate,
					Footer = collectionView.Footer,
					FooterTemplate = collectionView.FooterTemplate,
					EmptyView = collectionView.EmptyView
				};
				recyclerView.SetItemAnimator(null);
				recyclerView.SetAdapter(adapter);
				try
				{
					int sideSize = (int)recyclerView.Context.ToPixels(45);
					int sidePosition = useFooter ? 1 : 0;
					int emptyPosition = useFooter ? 0 : 1;
					int SideSize(global::Android.Views.View view) => vertical ? view.Height : view.Width;
					async Task AssertLayout()
					{
						if (vertical)
						{
							await AssertEventually(() =>
								recyclerView.FindViewHolderForAdapterPosition(emptyPosition)?.ItemView is { } empty &&
								empty.Height > 0 && empty.Height + sideSize == recyclerView.Height &&
								!recyclerView.CanScrollVertically(-1) && !recyclerView.CanScrollVertically(1));
						}
						else
						{
							await AssertHorizontalEmptyViewLayout(recyclerView, true, false, 0);
						}
					}

					await AssertLayout();
					var holder = Assert.IsType<TemplatedItemViewHolder>(recyclerView.FindViewHolderForAdapterPosition(sidePosition));
					Assert.Equal(sideSize, SideSize(holder.ItemView));

					var replacement = new HeaderFooterSize(45);
					if (useFooter)
						adapter.Footer = replacement;
					else
						adapter.Header = replacement;
					if (useProtectedFactory)
					{
						// Measure only the EmptyView so the side's native OnMeasure cannot refill the cache.
						recyclerView.SuppressLayout(true);
						try
						{
							adapter.OnBindViewHolder(holder, sidePosition);
							var empty = recyclerView.FindViewHolderForAdapterPosition(emptyPosition).ItemView;
							int MeasureEmptyView()
							{
								empty.ForceLayout();
								empty.Measure(0, 0); // EmptyView measures against the viewport, not these specs.
								return vertical ? empty.MeasuredHeight : empty.MeasuredWidth;
							}

							Assert.Equal(0, MeasureEmptyView());
							await DrainPostedSideReport(recyclerView);
							int available = SideSize(recyclerView) - sideSize;
							Assert.InRange(MeasureEmptyView(), available - 1, available + 1);
						}
						finally
						{
							recyclerView.SuppressLayout(false);
						}
					}
					else
					{
						adapter.NotifyItemChanged(sidePosition);
					}
					await AssertEventually(() => ReferenceEquals(holder.View.BindingContext, replacement));
					Assert.Same(holder, recyclerView.FindViewHolderForAdapterPosition(sidePosition));
					Assert.Equal(sideSize, SideSize(holder.ItemView));

					if (vertical)
						collectionView.HeightRequest = 250;
					else
						collectionView.WidthRequest = 250;
					int resizedSize = (int)recyclerView.Context.ToPixels(250);
					await AssertEventually(() => Math.Abs(SideSize(recyclerView) - resizedSize) <= 1);
					await AssertLayout();
				}
				finally
				{
					recyclerView.SetAdapter(originalAdapter);
					recyclerView.SetItemAnimator(originalAnimator);
				}
			});
		}

		sealed class ReusableCustomSideAdapter(CollectionView collectionView, bool useProtectedFactory) : EmptyViewAdapter(collectionView)
		{
			const int SideViewType = -1000;

			int SidePosition => HeaderTemplate is not null ? 0 : ItemCount - 1;

			public override int GetItemViewType(int position) => position == SidePosition ? SideViewType : base.GetItemViewType(position);

			public override RecyclerView.ViewHolder OnCreateViewHolder(global::Android.Views.ViewGroup parent, int viewType)
			{
				if (viewType != SideViewType)
					return base.OnCreateViewHolder(parent, viewType);

				var template = HeaderTemplate ?? FooterTemplate;
				return useProtectedFactory
					? CreateHeaderFooterViewHolder(Header ?? Footer, template, parent.Context)
					: new TemplatedItemViewHolder(new ItemContentView(parent.Context), template, isSelectionEnabled: false);
			}

			public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
			{
				if (position == SidePosition && holder is TemplatedItemViewHolder templated)
					BindTemplatedItemViewHolder(templated, HeaderTemplate is not null ? Header : Footer);
				else
					base.OnBindViewHolder(holder, position);
			}
		}

		sealed record HeaderFooterSize(double Size);

		static async Task DrainPostedSideReport(RecyclerView recyclerView)
		{
			var posted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			Assert.True(recyclerView.Post(posted.SetResult));
			await posted.Task.WaitAsync(TimeSpan.FromSeconds(5));
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task RecycledDirectEmptyViewSideSurvivesCustomBinding(bool useFooter, bool restoreLogicalChild)
		{
			SetupBuilder();
			var side = new Grid { WidthRequest = 45, HeightRequest = 35 };
			var collection = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsLayout = LinearItemsLayout.Horizontal,
				EmptyView = new Grid()
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				var recycler = handler.PlatformView;
				var originalAdapter = recycler.GetAdapter();
				using var adapter = new DirectSideBindingAdapter(collection, side, useFooter, restoreLogicalChild);
				recycler.SetAdapter(adapter);
				try
				{
					await AssertHorizontalEmptyViewLayout(recycler, !useFooter, useFooter, 0);
					int position = useFooter ? 1 : 0;
					var holder = Assert.IsType<SimpleViewHolder>(recycler.FindViewHolderForAdapterPosition(position));
					var container = Assert.IsAssignableFrom<ItemContentView>(holder.ItemView);
					var logicalChildren = ((IElementController)collection).LogicalChildren;
					int logicalChildCount = logicalChildren.Count;
					Assert.Equal(1, container.ChildCount);
					var nativeChild = container.GetChildAt(0);
					Assert.Contains(logicalChildren, child => ReferenceEquals(child, side));

					adapter.OnViewRecycled(holder);
					Assert.Null(side.Parent);
					Assert.DoesNotContain(logicalChildren, child => ReferenceEquals(child, side));
					nativeChild.Alpha = 1;
					adapter.OnBindViewHolder(holder, position);
					Assert.Equal(0.5f, nativeChild.Alpha);
					Assert.Equal(restoreLogicalChild, logicalChildren.Any(child => ReferenceEquals(child, side)));
					container.RequestLayout();
					container.Measure(
						AView.MeasureSpec.MakeMeasureSpec(container.Width, global::Android.Views.MeasureSpecMode.Exactly),
						AView.MeasureSpec.MakeMeasureSpec(container.Height, global::Android.Views.MeasureSpecMode.Exactly));

					await AssertEventually(() => ReferenceEquals(side.Parent, collection));
					Assert.Equal(1, container.ChildCount);
					Assert.Same(nativeChild, container.GetChildAt(0));
					Assert.Same(adapter.SideContext, side.BindingContext);
					Assert.Contains(logicalChildren, child => ReferenceEquals(child, side));
					Assert.Equal(logicalChildCount, logicalChildren.Count);

					side.WidthRequest = 70;
					await AssertEventually(() => container.Width == (int)recycler.Context.ToPixels(70));
					Assert.Same(holder, recycler.FindViewHolderForAdapterPosition(position));
					await AssertHorizontalEmptyViewLayout(recycler, !useFooter, useFooter, 0);

					adapter.OnViewRecycled(holder);
					Assert.DoesNotContain(logicalChildren, child => ReferenceEquals(child, side));
				}
				finally
				{
					recycler.SetAdapter(originalAdapter);
				}
			});
		}

		sealed class DirectSideBindingAdapter : EmptyViewAdapter
		{
			readonly View _side;
			readonly int _position;
			readonly bool _restoreLogicalChild;
			internal object SideContext { get; } = new();

			internal DirectSideBindingAdapter(CollectionView collection, View side, bool useFooter, bool restoreLogicalChild) : base(collection)
			{
				_side = side;
				_position = useFooter ? 1 : 0;
				_restoreLogicalChild = restoreLogicalChild;
				Header = useFooter ? null : side;
				Footer = useFooter ? side : null;
				EmptyView = collection.EmptyView;
			}

			public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
			{
				if (position == _position)
				{
					if (_restoreLogicalChild && _side.Parent != ItemsView)
						ItemsView.AddLogicalChild(_side);
					var container = (global::Android.Views.ViewGroup)holder.ItemView;
					container.GetChildAt(0).Alpha = 0.5f;
					_side.BindingContext = SideContext;
				}
				else
					base.OnBindViewHolder(holder, position);
			}
		}

		[Fact]
		public async Task ReportingEmptyViewSideSizeDoesNotAllocateWhenNoLayoutIsNeeded()
		{
			SetupBuilder();
			var collection = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsLayout = LinearItemsLayout.Horizontal,
				Header = "Header",
				EmptyView = new Grid()
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collection, async handler =>
			{
				var recycler = handler.PlatformView;
				await AssertHorizontalEmptyViewLayout(recycler, true, false, 0);
				var adapter = Assert.IsType<EmptyViewAdapter>(recycler.GetAdapter());
				Assert.Equal(0, MeasureSideReportAllocations(adapter, recycler, recycler.FindViewHolderForAdapterPosition(0)));
				Assert.Equal(0, MeasureSideReportAllocations(adapter, recycler, recycler.FindViewHolderForAdapterPosition(1)));
				Assert.Equal(0, MeasureSkippedSideReportAllocations(adapter, recycler));

				using var customAdapter = new EmptySideSizeReportAdapter(collection);
				customAdapter.TryScheduleCustomSideSizeReport(recycler);
				long pendingReportAllocations = MeasureSkippedSideReportAllocations(customAdapter, recycler);
				await DrainPostedSideReport(recycler);
				Assert.Equal(0, pendingReportAllocations);
			});
		}

		sealed class EmptySideSizeReportAdapter(CollectionView collectionView) : EmptyViewAdapter(collectionView)
		{
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static long MeasureSkippedSideReportAllocations(EmptyViewAdapter adapter, RecyclerView recycler)
		{
			for (int i = 0; i < 128; i++)
				adapter.TryScheduleCustomSideSizeReport(recycler);

			long start = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 128; i++)
				adapter.TryScheduleCustomSideSizeReport(recycler);
			return GC.GetAllocatedBytesForCurrentThread() - start;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static long MeasureSideReportAllocations(EmptyViewAdapter adapter, RecyclerView recycler, RecyclerView.ViewHolder holder)
		{
			for (int i = 0; i < 128; i++)
				adapter.ReportSideSize(recycler, holder);

			long start = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 128; i++)
				adapter.ReportSideSize(recycler, holder);
			return GC.GetAllocatedBytesForCurrentThread() - start;
		}

		[Fact]
		public async Task ReplacedEmptyViewHeaderDoesNotRetainCollectionView()
		{
			SetupBuilder();
			var header = new Grid { WidthRequest = 45, HeightRequest = 35 };
			var reference = await ReplaceHeaderAndDisconnectCollectionView(header);

			await AssertionExtensions.WaitForGC(reference);
			GC.KeepAlive(header);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		async Task<WeakReference> ReplaceHeaderAndDisconnectCollectionView(View header)
		{
			var host = new Grid();
			var collection = new CollectionView
			{
				ItemsLayout = LinearItemsLayout.Horizontal,
				Header = header,
				EmptyView = new Grid()
			};
			await CreateHandlerAndAddToWindow<LayoutHandler>(host, async _ =>
			{
				host.Add(collection);
				var handler = Assert.IsType<CollectionViewHandler>(collection.Handler);
				var recyclerView = handler.PlatformView;
				await AssertHorizontalEmptyViewLayout(recyclerView, true, false, 0);
				Assert.Same(header, Assert.IsType<SimpleViewHolder>(recyclerView.FindViewHolderForAdapterPosition(0)).View);
				collection.Header = null;
				await AssertHorizontalEmptyViewLayout(recyclerView, false, false, 0);
				Assert.Null(header.Parent);
				host.Remove(collection);
				((IElementHandler)handler).DisconnectHandler();
			});
			return new WeakReference(collection);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReboundDirectEmptyViewSideRestoresContentAndTracksSize(bool useFooter)
		{
			SetupBuilder();

			var side = new Grid { WidthRequest = 45, HeightRequest = 35 };
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = LinearItemsLayout.Horizontal,
				Header = useFooter ? null : side,
				Footer = useFooter ? side : null,
				EmptyView = new Grid()
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertHorizontalEmptyViewLayout(recyclerView, !useFooter, useFooter, 0);
				var adapter = Assert.IsType<EmptyViewAdapter>(recyclerView.GetAdapter());
				var position = useFooter ? 1 : 0;
				var holder = Assert.IsType<SimpleViewHolder>(recyclerView.FindViewHolderForAdapterPosition(position));
				var container = Assert.IsAssignableFrom<ItemContentView>(holder.ItemView);
				var logicalChildren = ((IElementController)collectionView).LogicalChildren;
				int logicalChildCount = logicalChildren.Count;
				Assert.Equal(1, container.ChildCount);
				var nativeChild = container.GetChildAt(0);
				Assert.Same(collectionView, side.Parent);
				Assert.Contains(logicalChildren, child => ReferenceEquals(child, side));

				adapter.OnViewRecycled(holder);
				Assert.Equal(0, container.ChildCount);
				Assert.Null(side.Parent);
				Assert.DoesNotContain(logicalChildren, child => ReferenceEquals(child, side));
				adapter.OnBindViewHolder(holder, position);
				Assert.Equal(1, container.ChildCount);
				Assert.Same(nativeChild, container.GetChildAt(0));
				Assert.Same(collectionView, side.Parent);
				Assert.Contains(logicalChildren, child => ReferenceEquals(child, side));
				Assert.Equal(logicalChildCount, logicalChildren.Count);

				side.WidthRequest = 70;
				await AssertEventually(() => holder.ItemView.Width == (int)recyclerView.Context.ToPixels(70));
				Assert.Same(holder, recyclerView.FindViewHolderForAdapterPosition(position));
				await AssertHorizontalEmptyViewLayout(recyclerView, !useFooter, useFooter, 0);
			});
		}

		static IItemsLayout CreateEmptyViewTestLayout(bool gridLayout, ItemsLayoutOrientation orientation, double spacing) =>
			gridLayout
				? new GridItemsLayout(2, orientation) { HorizontalItemSpacing = spacing, VerticalItemSpacing = spacing }
				: new LinearItemsLayout(orientation) { ItemSpacing = spacing };

		static DataTemplate CreateWidthRequestTemplate(string path = ".") => new DataTemplate(() =>
		{
			var view = new Grid { HeightRequest = 40 };
			view.SetBinding(VisualElement.WidthRequestProperty, path);
			return view;
		});

		sealed class WidthRequestTemplateSelector : DataTemplateSelector
		{
			readonly DataTemplate _template = CreateWidthRequestTemplate(nameof(HeaderFooterWidth.Width));

			protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => _template;
		}

		sealed class HeaderFooterWidth(double width) : BindableObject
		{
			public double Width { get; private set; } = width;

			public void SetWidth(double value)
			{
				Width = value;
				OnPropertyChanged(nameof(Width));
			}
		}

		static async Task AssertHorizontalEmptyViewLayout(RecyclerView recyclerView, bool hasHeader, bool hasFooter, double spacing,
			[System.Runtime.CompilerServices.CallerLineNumber] int callerLine = 0)
		{
			try
			{
				await AssertEventually(FitsViewport, timeout: 5000, message: "The EmptyView and header/footer did not fit inside the horizontal viewport.");
			}
			catch (Xunit.Sdk.XunitException ex)
			{
				var adapter = recyclerView.GetAdapter();
				string Describe(AView view) => view is null ? "not realized" : $"[{view.Left},{view.Right}] height={view.Height} measuredWidth={view.MeasuredWidth}";
				string DescribePosition(int position) => Describe(recyclerView.FindViewHolderForAdapterPosition(position)?.ItemView);
				throw new Xunit.Sdk.XunitException(
					$"{ex.Message} (line {callerLine}, width={recyclerView.Width}, height={recyclerView.Height}, spacing={spacing}, " +
					$"canScroll={recyclerView.CanScrollHorizontally(-1)}/{recyclerView.CanScrollHorizontally(1)}, " +
					$"header={(hasHeader ? DescribePosition(0) : "none")}, empty={DescribePosition(hasHeader ? 1 : 0)}, " +
					$"footer={(hasFooter ? DescribePosition((adapter?.ItemCount ?? 0) - 1) : "none")}).");
			}

			bool FitsViewport()
			{
				int expectedCount = 1 + (hasHeader ? 1 : 0) + (hasFooter ? 1 : 0);
				if (recyclerView.GetAdapter() is not EmptyViewAdapter adapter || adapter.ItemCount != expectedCount)
					return false;

				var header = hasHeader ? recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView : null;
				var empty = recyclerView.FindViewHolderForAdapterPosition(hasHeader ? 1 : 0)?.ItemView;
				var footer = hasFooter ? recyclerView.FindViewHolderForAdapterPosition(expectedCount - 1)?.ItemView : null;
				if (empty is null || empty.Width <= 0 || (hasHeader && header is null) || (hasFooter && footer is null))
					return false;

				int gap = 2 * (int)recyclerView.Context.ToPixels(spacing / 2);
				int nextLeft = recyclerView.PaddingLeft;

				if (header is not null)
				{
					if (Math.Abs(header.Left - nextLeft) > 2)
						return false;
					nextLeft = header.Right + gap;
				}

				if (Math.Abs(empty.Left - nextLeft) > 2)
					return false;
				nextLeft = empty.Right;

				if (footer is not null)
				{
					if (Math.Abs(footer.Left - (nextLeft + gap)) > 2)
						return false;
					nextLeft = footer.Right;
				}

				int viewportRight = recyclerView.Width - recyclerView.PaddingRight;
				return nextLeft <= viewportRight && Math.Abs(nextLeft - viewportRight) <= 2 &&
					Math.Abs(empty.Height - (recyclerView.Height - recyclerView.PaddingTop - recyclerView.PaddingBottom)) <= 2 &&
					!recyclerView.CanScrollHorizontally(-1) && !recyclerView.CanScrollHorizontally(1);
			}
		}

		[Theory]
		[InlineData(0, false)]
		[InlineData(1, false)]
		[InlineData(2, false)]
		[InlineData(0, true)]
		[InlineData(1, true)]
		[InlineData(2, true)]
		public async Task EmptyViewFillsHeightAfterSwitchingToHorizontalLayout(int headerFooterKind, bool gridLayout)
		{
			SetupBuilder();

			static Grid Header() => new Grid { WidthRequest = 45, HeightRequest = 35 };
			static Grid Footer() => new Grid { WidthRequest = 65, HeightRequest = 50 };
			IItemsLayout ItemsLayout(ItemsLayoutOrientation orientation) => gridLayout
				? new GridItemsLayout(2, orientation)
				: new LinearItemsLayout(orientation);

			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 220,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				ItemsLayout = ItemsLayout(ItemsLayoutOrientation.Vertical),
				EmptyView = new Grid { BackgroundColor = Colors.LightGray }
			};

			if (headerFooterKind == 1)
			{
				collectionView.HeaderTemplate = new DataTemplate(Header);
				collectionView.FooterTemplate = new DataTemplate(Footer);
			}
			else if (headerFooterKind == 2)
			{
				collectionView.Header = "Header";
				collectionView.Footer = "Footer";
			}
			else
			{
				collectionView.Header = Header();
				collectionView.Footer = Footer();
			}

			await CreateHandlerAndAddToWindow<IWindowHandler>(new ContentPage { Content = collectionView }, async _ =>
			{
				var recyclerView = Assert.IsType<CollectionViewHandler>(collectionView.Handler).PlatformView;

				async Task AssertEmptyViewHeight(bool horizontal)
				{
					await WaitForIssue40308Frames(recyclerView);
					Assert.IsType<EmptyViewAdapter>(recyclerView.GetAdapter());

					var empty = Assert.IsType<EmptyViewContentView>(
						recyclerView.FindViewHolderForAdapterPosition(1)?.ItemView);
					Assert.True(recyclerView.Height > 0);

					if (horizontal)
					{
						Assert.Equal(0, empty.Top);
						Assert.InRange(System.Math.Abs(recyclerView.Height - empty.Bottom), 0, 2);
						Assert.InRange(System.Math.Abs(recyclerView.Height - empty.Height), 0, 2);
						var content = Assert.IsType<Grid>(collectionView.EmptyView);
						Assert.InRange(System.Math.Abs(collectionView.Height - content.Height), 0, 1);
					}
					else
					{
						Assert.InRange(System.Math.Abs(recyclerView.Width - empty.Width), 0, 2);
						Assert.InRange(empty.Height, 1, recyclerView.Height - 1);
						if (headerFooterKind != 2)
						{
							int expectedHeight = recyclerView.Height - (int)recyclerView.Context.ToPixels(85);
							Assert.InRange(System.Math.Abs(expectedHeight - empty.Height), 0, 2);
						}
					}
				}

				await AssertEmptyViewHeight(false);

				collectionView.ItemsLayout = ItemsLayout(ItemsLayoutOrientation.Horizontal);
				await AssertEmptyViewHeight(true);

				int previousHeight = recyclerView.Height;
				int resizedHeight = (int)recyclerView.Context.ToPixels(180);
				Assert.True(System.Math.Abs(previousHeight - resizedHeight) > 2);
				collectionView.HeightRequest = 180;
				await AssertEventually(() => recyclerView.Height != previousHeight
					&& System.Math.Abs(recyclerView.Height - resizedHeight) <= 2);
				await AssertEmptyViewHeight(true);

				collectionView.ItemsLayout = ItemsLayout(ItemsLayoutOrientation.Vertical);
				await AssertEmptyViewHeight(false);

				collectionView.ItemsLayout = ItemsLayout(ItemsLayoutOrientation.Horizontal);
				await AssertEmptyViewHeight(true);

				collectionView.ItemsSource = new[] { "Item" };
				await WaitForIssue40308Frames(recyclerView);
				Assert.IsNotType<EmptyViewAdapter>(recyclerView.GetAdapter());

				collectionView.ItemsSource = null;
				await AssertEmptyViewHeight(true);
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
					Assert.True(ShowsView(viewHolder, view),
						$"Reload {reload}: position {position} should show {((Label)view).Text}, but shows {Describe(viewHolder)}");
				}

				// CollectionView footers are hosted by a RebindableFooterViewHolder (#42382)
				static bool ShowsView(global::AndroidX.RecyclerView.Widget.RecyclerView.ViewHolder viewHolder, View view)
				{
					if (viewHolder is SimpleViewHolder simpleViewHolder)
						return simpleViewHolder.View == view;

					if (viewHolder is not RebindableFooterViewHolder)
						return false;

					var platformView = view.Handler?.PlatformView as AView;
					for (var parent = platformView?.Parent; parent is not null; parent = parent.Parent)
					{
						if (ReferenceEquals(parent, viewHolder.ItemView))
							return true;
					}

					return false;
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

		[Theory]
		[InlineData(false, 2, 2, 3)]
		[InlineData(true, 2, 3, 3)]
		[InlineData(false, 3, -1, 4)]
		[InlineData(true, 3, -1, 4)]
		public void ObservableSourceGetPositionEnumeratesNonListOnce(bool hasHeader, int item, int expectedPosition, int expectedMoveNextCount)
		{
			SetupBuilder();
			var items = new CountingObservableEnumerable(3);
			using var source = new ObservableItemsSource(items, Application.Current, new MockCollectionChangedNotifier())
			{
				HasHeader = hasHeader
			};

			items.ResetCounts();
			int position = source.GetPosition(item);

			Assert.Equal(expectedPosition, position);
			Assert.Equal(1, items.EnumerationCount);
			Assert.Equal(expectedMoveNextCount, items.MoveNextCount);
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

		sealed class CountingObservableEnumerable(int count) : IEnumerable, INotifyCollectionChanged
		{
			public int EnumerationCount { get; private set; }
			public int MoveNextCount { get; private set; }

			event NotifyCollectionChangedEventHandler INotifyCollectionChanged.CollectionChanged
			{
				add { }
				remove { }
			}

			public void ResetCounts()
			{
				EnumerationCount = 0;
				MoveNextCount = 0;
			}

			public IEnumerator GetEnumerator()
			{
				EnumerationCount++;
				return Enumerate();
			}

			IEnumerator Enumerate()
			{
				for (int i = 0; i < count; i++)
				{
					MoveNextCount++;
					yield return i;
				}

				// Count the final MoveNext that returns false.
				MoveNextCount++;
			}
		}

		class MockCollectionChangedNotifier : ICollectionChangedNotifier
		{
			public int InsertCount;
			public int RemoveCount;
			public readonly List<(string Action, int Index, int Count)> Changes = new();

			public void NotifyDataSetChanged()
			{
				Changes.Add(("Reset", -1, 0));
			}

			public void NotifyItemChanged(IItemsViewSource source, int startIndex)
			{
			}

			public void NotifyItemInserted(IItemsViewSource source, int startIndex)
			{
				InsertCount += 1;
				Changes.Add(("Insert", startIndex, 1));
			}

			public void NotifyItemMoved(IItemsViewSource source, int fromPosition, int toPosition)
			{
			}

			public void NotifyItemRangeChanged(IItemsViewSource source, int startIndex, int count)
			{
				Changes.Add(("Change", startIndex, count));
			}

			public void NotifyItemRangeInserted(IItemsViewSource source, int startIndex, int count)
			{
				Changes.Add(("Insert", startIndex, count));
			}

			public void NotifyItemRangeRemoved(IItemsViewSource source, int startIndex, int count)
			{
				Changes.Add(("Remove", startIndex, count));
			}

			public void NotifyItemRemoved(IItemsViewSource source, int startIndex)
			{
				RemoveCount += 1;
				Changes.Add(("Remove", startIndex, 1));
			}
		}

		class RemovalObserver : RecyclerView.AdapterDataObserver
		{
			public int ResetCount;
			public readonly List<(int Index, int Count)> Removals = new();

			public override void OnChanged() => ResetCount++;

			public override void OnItemRangeRemoved(int positionStart, int itemCount)
			{
				Removals.Add((positionStart, itemCount));
			}
		}

		class InsertionObserver : RecyclerView.AdapterDataObserver
		{
			public int ResetCount;
			public readonly List<(int Index, int Count)> Insertions = new();
			public System.Action AfterInsertion { get; set; }

			public override void OnChanged() => ResetCount++;

			public override void OnItemRangeInserted(int positionStart, int itemCount)
			{
				Insertions.Add((positionStart, itemCount));
				AfterInsertion?.Invoke();
			}
		}

		sealed class MoveObserver : RecyclerView.AdapterDataObserver
		{
			public List<(int From, int To, int Count)> Moves { get; } = new();
			public int ResetCount { get; private set; }
			public System.Action AfterMove { get; set; }

			public override void OnChanged() => ResetCount++;

			public override void OnItemRangeMoved(int fromPosition, int toPosition, int itemCount)
			{
				Moves.Add((fromPosition, toPosition, itemCount));
				AfterMove?.Invoke();
			}
		}

		class ChangeObserver : RecyclerView.AdapterDataObserver
		{
			public int ResetCount;
			public readonly List<(int Index, int Count)> Changes = new();
			public System.Action AfterChange { get; set; }

			public override void OnChanged() => ResetCount++;

			public override void OnItemRangeChanged(int positionStart, int itemCount)
			{
				Changes.Add((positionStart, itemCount));
				AfterChange?.Invoke();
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

		[Theory]
		[InlineData(true, 2, 2, 1)]
		[InlineData(false, 1, 2, 1)]
		[InlineData(false, 1, 3, 2)]
		public async Task SpanningNativeRemovalDoesNotReconcileAcrossDecorations(bool header, int position, int count, int firstGroupShrink)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First", "Removed" };
				var second = new List<string> { "Removed", "Second" };
				var groups = new ObservableCollection<List<string>> { first, second };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = header ? new DataTemplate(() => new Label()) : null,
					GroupFooterTemplate = header ? null : new DataTemplate(() => new Label())
				};
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				// With two first-group deletions the wider range is rejected by the footer guard alone.
				first.RemoveRange(first.Count - firstGroupShrink, firstGroupShrink);
				second.RemoveAt(0);
				source.ReconcileNativeGroupCount(position, -count);

				groups.Remove(second);
				groups.Remove(first);
				Assert.Equal(new[] { ("Remove", 3, 3), ("Remove", 0, 3) }, notifier.Changes);
			});
		}

		[Theory]
		[InlineData(2, null)]
		[InlineData(1, null)]
		[InlineData(3, null)]
		[InlineData(0, null)]
		[InlineData(2, true)]
		[InlineData(2, false)]
		public async Task RemovingGroupsAfterSplitSingleNativeInsertionsUsesPublishedCounts(int secondPosition, bool? managedBefore)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var second = new List<string> { "Second" };
				var groups = new ObservableCollection<IEnumerable<string>> { first, second };
				var managed = new ObservableCollection<string> { "Managed" };
				if (managedBefore is bool before)
					groups.Insert(before ? 0 : groups.Count, managed);

				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var insertions = new InsertionObserver();
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(insertions);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					first.Insert(secondPosition == 0 ? 0 : 1, "Added to first");
					second.Insert(secondPosition == 3 ? 1 : 0, "Added to second");
					adapter.NotifyItemInserted(managedBefore == true ? 2 : 1);
					if (managedBefore.HasValue)
						managed.Add("Managed insertion");
					adapter.NotifyItemInserted(secondPosition + (managedBefore == true ? 2 : 0));

					if (managedBefore is bool beforeGroups)
						Assert.Equal(beforeGroups ? (1, 1) : (4, 1), insertions.Insertions[1]);

					groups.Remove(first);
					groups.Remove(second);
					var removalStart = managedBefore == true ? 2 : 0;
					Assert.Equal(new[] { (removalStart, 2), (removalStart, 2) }, observer.Removals);
					Assert.Equal(managedBefore.HasValue ? 2 : 0, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(insertions);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(true, false, false, null)]
		[InlineData(false, false, false, null)]
		[InlineData(true, true, false, null)]
		[InlineData(true, false, true, null)]
		[InlineData(false, false, true, null)]
		[InlineData(true, true, true, null)]
		[InlineData(true, false, false, "change")]
		[InlineData(false, false, false, "change")]
		[InlineData(true, false, false, "interior change")]
		[InlineData(true, true, false, "interior change")]
		[InlineData(true, false, false, "move")]
		[InlineData(true, true, false, "move")]
		[InlineData(false, false, false, "move")]
		public async Task RemovingGroupsAfterThreeNativeInsertionsUsesOnlyFullyPublishedCounts(
			bool publishThird, bool growLast, bool descending, string interleavedCallback)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var second = new List<string> { "Second" };
				var third = new List<string> { "Third" };
				var groups = new ObservableCollection<List<string>> { first, second, third, new() { "Last" } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					var insertionIndex = descending ? 0 : 1;
					first.Insert(insertionIndex, "Added to first");
					second.Insert(insertionIndex, "Added to second");
					third.Insert(insertionIndex, "Added to third");
					if (growLast)
						groups[3].Add("Unpublished");
					adapter.NotifyItemInserted(descending ? 2 : 1);
					adapter.NotifyItemInserted(descending ? 1 : 3);
					if (interleavedCallback == "change")
						adapter.NotifyItemChanged(0);
					else if (interleavedCallback == "interior change")
						adapter.NotifyItemChanged(2);
					else if (interleavedCallback == "move")
					{
						first.Reverse();
						adapter.NotifyItemMoved(1, 0);
					}
					if (publishThird)
						adapter.NotifyItemInserted(descending ? 0 : 5);

					groups.RemoveAt(0);
					if (publishThird && !growLast)
					{
						Assert.Equal((0, 2), Assert.Single(observer.Removals));
						Assert.Equal(0, observer.ResetCount);
					}
					else
					{
						Assert.Empty(observer.Removals);
						Assert.Equal(1, observer.ResetCount);
					}
					Assert.Equal(growLast ? 6 : 5, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, 512)]
		[InlineData(true, 512)]
		public async Task LargeSplitNativeGrowthKeepsGranularCallbacksUnlessBounded(bool bounded, int groupCount)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string switchName = "Microsoft.Maui.Controls.Android.UseBoundedNativeGroupGrowth";
				System.AppContext.TryGetSwitch(switchName, out var previousValue);
				var groups = new ObservableCollection<CountReadGroup>(
					Enumerable.Range(0, groupCount).Select(static _ => new CountReadGroup { "Original" }));
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);
				try
				{
					System.AppContext.SetSwitch(switchName, bounded);
					foreach (var group in groups)
					{
						group.Add("Inserted");
						group.CountReads = 0;
					}
					for (int n = 0; n < groupCount; n++)
						source.ReconcileNativeGroupCount(2 * n + 1, 1);

					if (bounded)
						Assert.InRange(groups.Sum(static group => group.CountReads), 1, 4096);

					groups.RemoveAt(0);

					Assert.Equal(bounded ? ("Reset", -1, 0) : ("Remove", 0, 2), Assert.Single(notifier.Changes));
					Assert.Equal(2 * (groupCount - 1), source.Count);
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previousValue);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task RemovingGroupAfterMixedOrderNativeInsertionsUsesOnlyFullyPublishedCounts(bool growLast)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var groups = new ObservableCollection<List<string>> { new() { "A" }, new() { "B" }, new() { "C" }, new() { "D" }, new() { "E" } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					groups[0].Add("x");
					groups[1].Add("y");
					groups[2].Add("z");
					groups[3].Add("w");
					if (growLast)
						groups[4].Add("Unpublished");
					adapter.NotifyItemInserted(1);
					adapter.NotifyItemInserted(4);
					adapter.NotifyItemInserted(3);
					adapter.NotifyItemInserted(7);

					groups.RemoveAt(0);
					if (growLast)
					{
						Assert.Empty(observer.Removals);
						Assert.Equal(1, observer.ResetCount);
					}
					else
					{
						Assert.Equal((0, 2), Assert.Single(observer.Removals));
						Assert.Equal(0, observer.ResetCount);
					}
					Assert.Equal(growLast ? 8 : 7, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task RemovingGroupAfterSuffixMoveDuringNativeGrowthRequiresCompletePublication(bool publishLastInsertion, bool splitGrowth)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var groups = new ObservableCollection<List<string>> { new() { "A" }, new() { "B" }, new() { "C" }, new() { "D", "E" } };
				if (!splitGrowth)
					groups.RemoveAt(2);
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					groups[0].Add("x");
					groups[1].Add("y");
					if (splitGrowth)
						groups[2].Add("z");
					adapter.NotifyItemInserted(1);
					if (splitGrowth)
						adapter.NotifyItemInserted(3);
					groups[^1].Reverse();
					var lastInsertionPosition = splitGrowth ? 5 : 3;
					adapter.NotifyItemMoved(lastInsertionPosition + 1, lastInsertionPosition);
					if (publishLastInsertion)
						adapter.NotifyItemInserted(lastInsertionPosition);

					groups.RemoveAt(0);
					if (publishLastInsertion)
						Assert.Equal((0, 2), Assert.Single(observer.Removals));
					else
						Assert.Empty(observer.Removals);
					Assert.Equal(publishLastInsertion ? 0 : 1, observer.ResetCount);
					Assert.Equal(splitGrowth ? 6 : 4, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(true, false, false)]
		[InlineData(false, false, false)]
		[InlineData(true, true, false)]
		[InlineData(true, false, true)]
		public async Task RemovingGroupAfterMixedNativeChangesRequiresPublishedBoundaries(
			bool publishBoundaries, bool pendingObservableChange, bool observableSibling)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "a", "b" };
				var second = new List<string> { "c", "d" };
				var observable = observableSibling ? new ObservableEnumerableGroup { "e" } : null;
				IEnumerable<string> sibling = observable is null ? new List<string> { "e" } : observable;
				var groups = new ObservableCollection<IEnumerable<string>> { first, second, sibling };
				var prefix = new ObservableEnumerableGroup { "Prefix" };
				int offset = pendingObservableChange ? 1 : 0;
				if (pendingObservableChange)
					groups.Insert(0, prefix);
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					first.RemoveAt(1);
					first.AddRange(["x", "y"]);
					second.RemoveAt(1);
					second.AddRange(["z", "w"]);
					if (pendingObservableChange)
						RunWhileUiQueueIsBlocked(() => prefix.Add("Unpublished"));
					var enumerations = observable?.Enumerations;
					adapter.NotifyItemRemoved(offset + 1);
					adapter.NotifyItemRemoved(offset + 2);
					adapter.NotifyItemRangeInserted(offset + (publishBoundaries ? 1 : 2), 2);
					adapter.NotifyItemRangeInserted(offset + 4, 2);
					Assert.Equal(enumerations, observable?.Enumerations);
					observer.Removals.Clear();

					groups.RemoveAt(offset);
					if (publishBoundaries && !pendingObservableChange)
					{
						Assert.Equal((0, 3), Assert.Single(observer.Removals));
						Assert.Equal(0, observer.ResetCount);
					}
					else
					{
						Assert.Empty(observer.Removals);
						Assert.Equal(1, observer.ResetCount);
					}
					Assert.Equal(pendingObservableChange ? 6 : 4, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task RemovingGroupAfterNativeGrowthAndReplacementUsesPublishedCounts()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "a" };
				var second = new List<string> { "b" };
				var third = new List<string> { "c" };
				var groups = new ObservableCollection<List<string>> { first, second, third, new() { "d" } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					first.Add("x");
					second.Add("y");
					third.Clear();
					third.AddRange(["z", "w"]);
					adapter.NotifyItemInserted(1);
					adapter.NotifyItemInserted(3);
					adapter.NotifyItemRemoved(4);
					adapter.NotifyItemRangeInserted(4, 2);
					observer.Removals.Clear();

					groups.RemoveAt(0);

					Assert.Equal((0, 2), Assert.Single(observer.Removals));
					Assert.Equal(0, observer.ResetCount);
					Assert.Equal(5, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(0, false)]
		[InlineData(0, true)]
		[InlineData(1, false)]
		[InlineData(1, true)]
		[InlineData(2, false)]
		[InlineData(2, true)]
		public async Task RemovingGroupAfterMixedNativeChangesDoesNotUseStalePrefixCounts(int transfers, bool unpublishedGrowth)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "m0", "m1" };
				if (transfers == 2)
					first.Add("m2");
				var middle = new List<string> { "n" };
				var last = new List<string> { "a", "b" };
				var removalPosition = first.Count + middle.Count + 1;
				var destination = first.Count + middle.Count - 1;
				var groups = new ObservableCollection<List<string>> { first, middle, last };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					last.RemoveAt(1);
					last.AddRange(["x", "y"]);
					if (unpublishedGrowth)
						last.Add("unpublished");
					for (int i = 0; i < transfers; i++)
					{
						middle.Add(first[1]);
						first.RemoveAt(1);
					}
					if (transfers == 0)
						first.Reverse();

					adapter.NotifyItemRemoved(removalPosition);
					if (transfers == 0)
						adapter.NotifyItemMoved(0, 1);
					for (int i = 0; i < transfers; i++)
						adapter.NotifyItemMoved(1, destination);
					adapter.NotifyItemRangeInserted(removalPosition, 2);
					observer.Removals.Clear();

					groups.RemoveAt(0);
					if (unpublishedGrowth)
						Assert.Empty(observer.Removals);
					else
						Assert.Equal((0, transfers == 0 ? 2 : 1), Assert.Single(observer.Removals));
					Assert.Equal(unpublishedGrowth ? 1 : 0, observer.ResetCount);
					Assert.Equal(4 + transfers + (unpublishedGrowth ? 1 : 0), adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData("prefix replacement")]
		[InlineData("suffix replacement")]
		[InlineData("suffix move")]
		[InlineData("shared boundary")]
		public async Task ManagedChildChangeDuringUnfinishedNativeBatchUsesPublishedPosition(string scenario)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "a" };
				var second = new List<string> { "c" };
				var observable = new ObservableCollection<string> { "b" };
				var beforeBatch = scenario == "prefix replacement";
				var move = scenario == "suffix move";
				var atBoundary = scenario == "shared boundary";
				if (move)
					observable.Add("other");
				var groups = new ObservableCollection<IList<string>> { first, second };
				groups.Insert(beforeBatch ? 0 : atBoundary ? 1 : groups.Count, observable);
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = new DataTemplate(() => new Label()),
					GroupFooterTemplate = atBoundary ? null : new DataTemplate(() => new Label()),
				};
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var changes = new ChangeObserver();
				using var moves = new MoveObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(changes);
				adapter.RegisterAdapterDataObserver(moves);

				try
				{
					first.AddRange(["x", "y"]);
					first.RemoveAt(2);
					second.Add("z");

					var editOffset = beforeBatch ? 3 : 0;
					adapter.NotifyItemRangeInserted(editOffset + 2, 2);
					if (move)
						observable.Move(0, 1);
					else
						observable[0] = "replacement";
					if (atBoundary)
					{
						Assert.Empty(changes.Changes);
						Assert.Equal(1, changes.ResetCount);
						return;
					}

					adapter.NotifyItemRemoved(editOffset + 3);
					adapter.NotifyItemInserted(editOffset + 6);

					if (move)
						Assert.Equal((9, 10, 1), Assert.Single(moves.Moves));
					else
						Assert.Equal((beforeBatch ? 1 : 9, 1), Assert.Single(changes.Changes));
					Assert.Equal(0, changes.ResetCount);
					Assert.Equal(move ? 12 : 11, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(moves);
					adapter.UnregisterAdapterDataObserver(changes);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task RemovingGroupAfterInterleavedNativeContentChangeRequiresCompleteStructuralBatch(bool decorated, bool unpublishedGrowth)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "a", "b" };
				var second = new List<string> { "c" };
				var groups = new ObservableCollection<List<string>> { first, second };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				if (decorated)
				{
					collectionView.GroupHeaderTemplate = new DataTemplate(() => new Label());
					collectionView.GroupFooterTemplate = new DataTemplate(() => new Label());
				}
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					first.RemoveAt(1);
					first.AddRange(["x", "y"]);
					second[0] = "C";
					if (unpublishedGrowth)
						second.Add("unpublished");
					var editPosition = decorated ? 2 : 1;
					adapter.NotifyItemRemoved(editPosition);
					adapter.NotifyItemChanged(decorated ? 4 : 1);
					adapter.NotifyItemRangeInserted(editPosition, 2);
					observer.Removals.Clear();

					groups.RemoveAt(0);
					var decorationCount = decorated ? 2 : 0;
					if (unpublishedGrowth)
						Assert.Empty(observer.Removals);
					else
						Assert.Equal((0, 3 + decorationCount), Assert.Single(observer.Removals));
					Assert.Equal(unpublishedGrowth ? 1 : 0, observer.ResetCount);
					Assert.Equal((unpublishedGrowth ? 2 : 1) + decorationCount, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(16, false, false, false, false)]
		[InlineData(17, false, false, false, false)]
		[InlineData(16, false, true, false, true)]
		[InlineData(16, true, false, false, false)]
		[InlineData(17, true, false, false, false)]
		[InlineData(17, true, true, false, true)]
		[InlineData(64, true, false, true, false)]
		[InlineData(65, true, false, false, false)]
		[InlineData(65, true, false, true, true)]
		public async Task RemovingGroupAfterLargeMixedNativeBatchUsesPublishedCounts(
			int replacements, bool interleaveGroups, bool unpublishedGroupGrowth, bool boundedReplay, bool expectReset)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var second = new List<string> { "Second" };
				for (int n = 0; n < replacements; n++)
				{
					first.Add($"First {n}");
					second.Add($"Second {n}");
				}

				var groups = new ObservableCollection<IEnumerable<string>> { first, second };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				const string replaySwitch = "Microsoft.Maui.Controls.Android.UseBoundedNativeGroupBatches";
				System.AppContext.TryGetSwitch(replaySwitch, out var previousReplay);
				try
				{
					System.AppContext.SetSwitch(replaySwitch, boundedReplay);
					for (int n = 1; n <= replacements; n++)
					{
						first[n] = $"New first {n}";
						second[n] = $"New second {n}";
					}
					if (unpublishedGroupGrowth)
						second.Add("Unpublished");

					if (interleaveGroups)
					{
						for (int n = replacements; n > 0; n--)
						{
							adapter.NotifyItemRemoved(1);
							adapter.NotifyItemRemoved(n + 1);
						}
						for (int n = 1; n <= replacements; n++)
						{
							adapter.NotifyItemInserted(n);
							adapter.NotifyItemInserted(2 * n + 1);
						}
					}
					else
					{
						for (int n = 0; n < replacements; n++)
							adapter.NotifyItemRemoved(1);
						for (int n = 0; n < replacements; n++)
							adapter.NotifyItemRemoved(2);
						for (int n = 1; n <= replacements; n++)
							adapter.NotifyItemInserted(n);
						for (int n = 1; n <= replacements; n++)
							adapter.NotifyItemInserted(replacements + 1 + n);
					}
					observer.Removals.Clear();

					groups.RemoveAt(0);

					if (expectReset)
					{
						Assert.Empty(observer.Removals);
						Assert.Equal(1, observer.ResetCount);
					}
					else
					{
						Assert.Equal((0, replacements + 1), Assert.Single(observer.Removals));
						Assert.Equal(0, observer.ResetCount);
					}
					Assert.Equal(replacements + (unpublishedGroupGrowth ? 2 : 1), adapter.ItemCount);
				}
				finally
				{
					System.AppContext.SetSwitch(replaySwitch, previousReplay);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task RemovingDecoratedGroupAfterMixedNativeChangesRequiresIntactDecorations(bool removesOnlyItems)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "a", "b" };
				var second = new List<string> { "c", "d" };
				var groups = new ObservableCollection<IEnumerable<string>> { first, second };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = new DataTemplate(() => new Label()),
					GroupFooterTemplate = new DataTemplate(() => new Label()),
				});
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					first.RemoveAt(1);
					first.AddRange(["x", "y"]);
					second.RemoveAt(1);
					second.AddRange(["z", "w"]);
					adapter.NotifyItemRemoved(2);
					adapter.NotifyItemRemoved(removesOnlyItems ? 5 : 6);
					// Both insertions are immediately before the corresponding footer.
					adapter.NotifyItemRangeInserted(2, 2);
					adapter.NotifyItemRangeInserted(7, 2);
					observer.Removals.Clear();

					groups.RemoveAt(0);

					if (removesOnlyItems)
					{
						Assert.Equal((0, 5), Assert.Single(observer.Removals));
						Assert.Equal(0, observer.ResetCount);
					}
					else
					{
						Assert.Empty(observer.Removals);
						Assert.Equal(1, observer.ResetCount);
					}
					Assert.Equal(5, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task RemovingDecoratedGroupAfterSplitNativeRemovalsUsesPublishedCount(bool completeBatch)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "a" };
				var groups = new ObservableCollection<IEnumerable<string>> { first, new List<string> { "b" } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = new DataTemplate(() => new Label()),
					GroupFooterTemplate = new DataTemplate(() => new Label()),
				});
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					first.AddRange(["x", "y", "z"]);
					first.RemoveRange(2, 2);
					adapter.NotifyItemRangeInserted(2, 3);
					adapter.NotifyItemRemoved(3);
					if (completeBatch)
						adapter.NotifyItemRemoved(3);
					observer.Removals.Clear();

					groups.RemoveAt(0);

					if (completeBatch)
					{
						Assert.Equal((0, 4), Assert.Single(observer.Removals));
						Assert.Equal(0, observer.ResetCount);
					}
					else
					{
						Assert.Empty(observer.Removals);
						Assert.Equal(1, observer.ResetCount);
					}
					Assert.Equal(3, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData("managed insert")]
		[InlineData("native insert")]
		[InlineData("native change")]
		public async Task PrefixNotificationPreservesPendingDecoratedNativeChanges(string edit)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var prefix = new ObservableCollection<string> { "m" };
				var plainPrefix = new List<string> { "m" };
				var last = new List<string> { "a" };
				var groups = new ObservableCollection<IEnumerable<string>> { edit == "managed insert" ? prefix : plainPrefix, last };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = new DataTemplate(() => new Label()),
					GroupFooterTemplate = new DataTemplate(() => new Label()),
				});
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					last.AddRange(["x", "y"]);
					last.RemoveAt(2);
					adapter.NotifyItemRangeInserted(5, 2);
					if (edit == "managed insert")
						prefix.Add("n");
					else if (edit == "native insert")
					{
						plainPrefix.Add("n");
						adapter.NotifyItemInserted(2);
					}
					else
					{
						plainPrefix[0] = "n";
						adapter.NotifyItemChanged(1);
					}
					var prefixSize = edit == "native change" ? 3 : 4;
					adapter.NotifyItemRemoved(prefixSize + 3);
					observer.Removals.Clear();

					groups.RemoveAt(1);

					Assert.Equal((prefixSize, 4), Assert.Single(observer.Removals));
					Assert.Equal(0, observer.ResetCount);
					Assert.Equal(prefixSize, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData("insert")]
		[InlineData("remove")]
		public async Task OuterPrefixChangePreservesPendingDecoratedNativeChanges(string edit)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var last = new List<string> { "a" };
				var groups = new ObservableCollection<List<string>> { new() { "m" }, last };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = new DataTemplate(() => new Label()),
					GroupFooterTemplate = new DataTemplate(() => new Label()),
				});
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					last.AddRange(["x", "y"]);
					last.RemoveAt(2);
					adapter.NotifyItemRangeInserted(5, 2);
					if (edit == "insert")
						groups.Insert(0, new() { "n" });
					else
						groups.RemoveAt(0);

					var prefixSize = edit == "insert" ? 6 : 0;
					adapter.NotifyItemRemoved(prefixSize + 3);
					observer.Removals.Clear();
					groups.RemoveAt(groups.Count - 1);

					Assert.Equal((prefixSize, 4), Assert.Single(observer.Removals));
					Assert.Equal(0, observer.ResetCount);
					Assert.Equal(prefixSize, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData("disjoint")]
		[InlineData("unresolved")]
		[InlineData("overlap")]
		public async Task NativeInsertionPreservesPendingBoundaryRowsOrRefreshesWhenUnresolved(string scenario)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var second = new List<string> { "Second" };
				var third = new List<string> { "Third" };
				var groups = new ObservableCollection<IEnumerable<string>> { first, second, third };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);

				first.Add("Added to first");
				second.Insert(0, "Added to second");
				source.ReconcileNativeGroupCount(1, 1);
				if (scenario == "overlap")
				{
					second.Add("Another addition to second");
					source.ReconcileNativeGroupCount(3, 1);
				}
				else
				{
					third.Add("Added to third");
					source.ReconcileNativeGroupCount(4, 1);
				}
				if (scenario == "disjoint")
					source.ReconcileNativeGroupCount(2, 1);

				groups.Remove(first);

				if (scenario == "disjoint")
				{
					groups.Remove(second);
					groups.Remove(third);
					Assert.Equal(new[] { ("Remove", 0, 2), ("Remove", 0, 2), ("Remove", 0, 2) }, notifier.Changes);
				}
				else
				{
					Assert.Equal(("Reset", -1, 0), Assert.Single(notifier.Changes));
				}
			});
		}

		[Fact]
		public async Task ManagedInsertionBetweenPendingNativeGroupsReloadsBeforePublishing()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var managed = new ObservableCollection<string>();
				var last = new List<string> { "Last" };
				var groups = new ObservableCollection<IEnumerable<string>> { first, managed, last };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new InsertionObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					first.Add("Added to first");
					last.Insert(0, "Added to last");
					adapter.NotifyItemInserted(1);
					Assert.Equal((1, 1), Assert.Single(observer.Insertions));
					observer.Insertions.Clear();

					managed.Add("Managed");
					Assert.Equal(1, observer.ResetCount);
					Assert.Empty(observer.Insertions);

					managed.Add("Another managed item");
					Assert.Equal((3, 1), Assert.Single(observer.Insertions));
					Assert.Equal(1, observer.ResetCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task RemovingMutatedGroupUsesPreviouslyReportedItemCount(bool hasGroupHeader, bool hasGroupFooter)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First 1", "First 2" };
				var changing = new List<string>();
				var last = new List<string> { "Last" };
				var groups = new ObservableCollection<IList<string>> { first, changing, last };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = hasGroupHeader ? new DataTemplate(() => new Label()) : null,
					GroupFooterTemplate = hasGroupFooter ? new DataTemplate(() => new Label()) : null
				};
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier)
				{
					HasHeader = true,
					HasFooter = true
				};

				var groupDecorationCount = (hasGroupHeader ? 1 : 0) + (hasGroupFooter ? 1 : 0);
				var startIndex = 1 + groupDecorationCount + first.Count;

				void AssertChange(string action, int count)
				{
					if (count == 0)
						Assert.Empty(notifier.Changes);
					else
						Assert.Equal((action, startIndex, count), Assert.Single(notifier.Changes));

					notifier.Changes.Clear();
				}

				for (int i = 0; i < 2; i++)
				{
					changing.AddRange(new[] { "One", "Two", "Three", "Four" });
					groups.RemoveAt(1);
					AssertChange("Remove", groupDecorationCount);
					groups.Insert(1, changing);
					AssertChange("Insert", groupDecorationCount + 4);

					changing.Clear();
					groups.RemoveAt(1);
					AssertChange("Remove", groupDecorationCount + 4);
					groups.Insert(1, changing);
					AssertChange("Insert", groupDecorationCount);
				}
			});
		}

		[Fact]
		public async Task RemovingMutatedGroupUsesUpdatedSizesOfObservableGroups()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new ObservableCollection<string> { "First" };
				var changing = new List<string> { "Original" };
				var groups = new ObservableCollection<IList<string>> { first, changing };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = new DataTemplate(() => new Label())
				};
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier) { HasHeader = true };

				first.Add("Another");
				notifier.Changes.Clear();

				changing.Add("New");
				groups.RemoveAt(1);
				Assert.Equal(("Remove", 4, 2), Assert.Single(notifier.Changes));

				notifier.Changes.Clear();
				groups.Insert(1, changing);
				Assert.Equal(("Insert", 4, 3), Assert.Single(notifier.Changes));

				first.RemoveAt(0);
				notifier.Changes.Clear();
				changing.Clear();
				groups.RemoveAt(1);
				Assert.Equal(("Remove", 3, 3), Assert.Single(notifier.Changes));
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task RemovingMutatedGroupAfterAdapterRefreshUsesPublishedCount(bool updateHeader)
		{
			SetupBuilder();

			var first = new List<string> { "First" };
			var second = new List<string> { "Second" };
			var groups = new ObservableCollection<IList<string>> { first, second };
			var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };

			await InvokeOnMainThreadAsync(() =>
			{
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new RemovalObserver();
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					recyclerView.SetAdapter(adapter);
					first.Add("Added first");
					if (updateHeader)
						collectionView.Header = "Header";
					else
						collectionView.Footer = "Footer";

					Assert.Equal(4, adapter.ItemCount);
					groups.RemoveAt(0);
					Assert.Equal((updateHeader ? 1 : 0, 2), Assert.Single(observer.Removals));

					observer.Removals.Clear();
					recyclerView.SetAdapter(null);
					second.Add("Added second");
					recyclerView.SetAdapter(adapter);
					second.Add("Added after reattachment");
					adapter.NotifyDataSetChanged();
					groups.RemoveAt(0);
					Assert.Equal((updateHeader ? 1 : 0, 3), Assert.Single(observer.Removals));
				}
				finally
				{
					recyclerView.SetAdapter(null);
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public async Task OversizedManagedChildChangePublishesCoveredGroupRedistribution()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var child = new ObservableEnumerableGroup { "M1", "M2" };
				var source = new List<string> { "A", "B" };
				var destination = new List<string> { "C" };
				var groups = new ObservableCollection<IEnumerable<string>>
				{
					new[] { "P1", "P2", "P3" }, child, source, destination
				};
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var changes = new ChangeObserver();
				using var removals = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(changes);
				adapter.RegisterAdapterDataObserver(removals);
				try
				{
					destination.Add(source[1]);
					source.RemoveAt(1);
					child.ReplaceRange(0, "X", "Y");
					Assert.Equal((3, 5), Assert.Single(changes.Changes));
					groups.RemoveAt(2);
					Assert.Equal((5, 1), Assert.Single(removals.Removals));
					Assert.Equal(7, adapter.ItemCount);
					Assert.Equal(0, changes.ResetCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(removals);
					adapter.UnregisterAdapterDataObserver(changes);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false, false, false, false)]
		[InlineData(true, false, false, false, false, false)]
		[InlineData(false, true, false, false, false, false)]
		[InlineData(true, true, false, false, false, false)]
		[InlineData(false, true, true, false, false, false)]
		[InlineData(true, true, true, false, false, false)]
		[InlineData(true, true, true, true, false, false)]
		[InlineData(true, true, true, true, true, false)]
		[InlineData(true, true, true, true, true, true)]
		public async Task RemovingGroupAfterNativeRefreshThroughForwardingSourceUsesPublishedCount(
			bool attach, bool temporaryFirst, bool recreate, bool createBeforeDispose, bool refreshBeforeDispose, bool initiallyEmpty)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				List<string> last = new() { "Survivor" };
				ObservableCollection<List<string>> groups = initiallyEmpty ? new() : new() { first, last };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new ForwardingGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups }, temporaryFirst);
				using var observer = new RemovalObserver();
				if (attach)
					recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					if (recreate)
						adapter.RecreateItemsSource(createBeforeDispose, refreshBeforeDispose);

					if (initiallyEmpty)
					{
						groups.Add(first);
						groups.Add(last);
					}

					first.Add("Added before refresh");
					adapter.NotifyDataSetChanged();
					Assert.Equal(3, adapter.ItemCount);

					groups.RemoveAt(0);
					Assert.Equal((0, 2), Assert.Single(observer.Removals));
					Assert.Equal(refreshBeforeDispose ? 2 : 1, observer.ResetCount);
					Assert.Equal(1, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					if (attach)
						recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task CustomAdapterStartsObservingCountsAfterGroupingBeforeAttachment()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var groups = new ObservableCollection<List<string>> { first, new() { "Survivor" } };
				var view = new CollectionView { ItemsSource = groups };
				using var adapter = new RecreatingGroupedAdapter(view);
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var observer = new RemovalObserver();

				view.IsGrouped = true;
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					adapter.RecreateItemsSource();
					first.Add("Added before refresh");
					adapter.NotifyDataSetChanged();

					groups.RemoveAt(0);
					Assert.Equal((0, 2), Assert.Single(observer.Removals));
					Assert.Equal(1, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		sealed class RecreatingGroupedAdapter(GroupableItemsView view)
			: GroupableItemsViewAdapter<GroupableItemsView, IGroupableItemsViewSource>(view)
		{
			public void RecreateItemsSource()
			{
				ItemsSource.Dispose();
				ItemsSource = CreateItemsSource();
				NotifyDataSetChanged();
			}
		}

		[Theory]
		[InlineData(false, false, false, true, false)]
		[InlineData(true, false, false, true, false)]
		[InlineData(true, true, false, true, false)]
		[InlineData(true, false, true, true, false)]
		[InlineData(true, true, true, true, false)]
		[InlineData(true, false, true, false, false)]
		[InlineData(true, false, true, false, true)]
		public async Task ForwardingGroupedAdapterTracksSourceRecreatedFromUngroupedOrNull(
			bool attachBeforeRecreating, bool registerBeforeAttach, bool assignBeforeAttach, bool initiallyGrouped, bool groupBeforeAttach)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var groups = new ObservableCollection<List<string>> { first, new() { "Survivor" } };
				var view = new CollectionView { IsGrouped = initiallyGrouped, ItemsSource = initiallyGrouped ? null : groups };
				using var adapter = new ForwardingGroupedAdapter(view, temporaryFirst: false);
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var observer = new RemovalObserver();
				if (assignBeforeAttach)
					view.ItemsSource = groups;
				if (groupBeforeAttach)
					view.IsGrouped = true;
				if (!attachBeforeRecreating)
					RecreateSource();
				if (registerBeforeAttach)
					adapter.RegisterAdapterDataObserver(observer);
				recyclerView.SetAdapter(adapter);
				if (!registerBeforeAttach)
					adapter.RegisterAdapterDataObserver(observer);

				try
				{
					if (attachBeforeRecreating)
						RecreateSource();

					first.Add("Added before refresh");
					adapter.NotifyDataSetChanged();
					groups.RemoveAt(0);
					Assert.Equal((0, 2), Assert.Single(observer.Removals));
					Assert.Equal(1, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}

				void RecreateSource()
				{
					view.ItemsSource = groups;
					view.IsGrouped = true;
					adapter.RecreateItemsSource(createBeforeDispose: false, refreshBeforeDispose: false);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ForwardingGroupedAdapterTracksReplacementInsideInstalledWrapper(bool refreshBeforeSwap)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var groups = new ObservableCollection<List<string>> { first, new() { "Survivor" } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new ForwardingGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups }, temporaryFirst: false);
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					adapter.ReplaceWrappedSource(refreshBeforeSwap);
					first.Add("Added before refresh");
					adapter.NotifyDataSetChanged();
					Assert.Equal(3, adapter.ItemCount);

					groups.RemoveAt(0);
					Assert.Equal((0, 2), Assert.Single(observer.Removals));
					Assert.Equal(1, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		sealed class ForwardingGroupedAdapter(GroupableItemsView view, bool temporaryFirst) : GroupableItemsViewAdapter<GroupableItemsView, IGroupableItemsViewSource>(view)
		{
			public void ReplaceWrappedSource(bool refreshBeforeSwap)
			{
				var replacement = base.CreateItemsSource();
				if (refreshBeforeSwap)
					NotifyDataSetChanged();
				((ForwardingGroupedSource)ItemsSource).ReplaceInner(replacement);
			}

			public void RecreateItemsSource(bool createBeforeDispose, bool refreshBeforeDispose)
			{
				var old = ItemsSource;
				var next = createBeforeDispose ? CreateItemsSource() : null;
				if (refreshBeforeDispose)
				{
					ItemsSource = next;
					try
					{
						NotifyDataSetChanged();
					}
					finally
					{
						old.Dispose();
					}
					return;
				}
				old.Dispose();
				ItemsSource = next ?? CreateItemsSource();
			}

			protected override IGroupableItemsViewSource CreateItemsSource()
			{
				if (temporaryFirst)
				{
					using var firstTemporary = base.CreateItemsSource();
					var wrapped = base.CreateItemsSource();
					using var lastTemporary = base.CreateItemsSource();
					return new ForwardingGroupedSource(wrapped);
				}

				var source = base.CreateItemsSource();
				// A temporary factory result must not replace the source used by the wrapper.
				base.CreateItemsSource().Dispose();
				return new ForwardingGroupedSource(source);
			}
		}

		[Fact]
		public async Task DetachedGroupedAdapterDoesNotRetainReplacedItemsSource()
		{
			SetupBuilder();
			var (adapter, view) = await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new ObservableCollection<List<string>> { new() { "Old" } }
				};
				using var recyclerView = new RecyclerView(MauiContext.Context);
				var groupedAdapter = new ForwardingGroupedAdapter(collectionView, temporaryFirst: false);
				recyclerView.SetAdapter(groupedAdapter);
				recyclerView.SetAdapter(null);
				return (groupedAdapter, collectionView);
			});
			try
			{
				await view.Dispatcher.DispatchAsync(() => { });
				var oldSource = await InvokeOnMainThreadAsync(() => ReplaceDetachedGroupedItemsSource(adapter, view));
				await AssertionExtensions.WaitForGC(oldSource);
				await InvokeOnMainThreadAsync(() =>
				{
					var groups = (ObservableCollection<List<string>>)view.ItemsSource;
					using var observer = new RemovalObserver();
					adapter.RegisterAdapterDataObserver(observer);
					try
					{
						var first = new List<string> { "New" };
						groups.Add(first);
						groups.Add(new() { "Survivor" });
						first.Add("Added before refresh");
						adapter.NotifyDataSetChanged();
						groups.RemoveAt(0);
						Assert.Equal((0, 2), Assert.Single(observer.Removals));
						Assert.Equal(1, adapter.ItemCount);
					}
					finally
					{
						adapter.UnregisterAdapterDataObserver(observer);
					}
				});
				System.GC.KeepAlive(adapter);
			}
			finally
			{
				await InvokeOnMainThreadAsync(() => adapter.Dispose());
			}
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static System.WeakReference[] ReplaceDetachedGroupedItemsSource(ForwardingGroupedAdapter adapter, CollectionView view)
		{
			var oldSource = new System.WeakReference(adapter.ItemsSource);
			var oldGroups = new System.WeakReference(view.ItemsSource);
			view.ItemsSource = new ObservableCollection<List<string>>();
			adapter.RecreateItemsSource(createBeforeDispose: false, refreshBeforeDispose: false);
			adapter.NotifyDataSetChanged();
			return [oldSource, oldGroups];
		}

		sealed class ForwardingGroupedSource(IGroupableItemsViewSource inner, bool decorateChildren = false, bool readOnlyGroups = false, int facade = 0) : IGroupableItemsViewSource
		{
			public void ReplaceInner(IGroupableItemsViewSource replacement)
			{
				var previous = inner;
				inner = replacement;
				previous.Dispose();
			}

			public int Count => inner.Count;
			public bool HasHeader { get => inner.HasHeader; set => inner.HasHeader = value; }
			public bool HasFooter { get => inner.HasFooter; set => inner.HasFooter = value; }
			public int GetPosition(object item) => inner.GetPosition(item);
			public object GetItem(int position) => inner.GetItem(position);
			public bool IsHeader(int position) => inner.IsHeader(position);
			public bool IsFooter(int position) => inner.IsFooter(position);
			public (int group, int index) GetGroupAndIndex(int position) => inner.GetGroupAndIndex(position);
			public object GetGroup(int groupIndex)
			{
				var group = inner.GetGroup(groupIndex);
				return readOnlyGroups && group is IList<string> list
					? facade switch
					{
						1 => new ReadOnlyStringList(list),
						2 => ArrayList.ReadOnly((IList)list),
						3 => new ReadOnlyStringList(new List<string>(list)),
						4 => ArrayList.ReadOnly((IList)new List<string>(list)),
						_ => new ReadOnlyCollection<string>(list),
					}
					: group;
			}
			public IItemsViewSource GetGroupItemsViewSource(int groupIndex)
			{
				var group = inner.GetGroupItemsViewSource(groupIndex);
				return decorateChildren && group != null ? new ForwardingItemsSource(group) : group;
			}
			public bool IsGroupHeader(int position) => inner.IsGroupHeader(position);
			public bool IsGroupFooter(int position) => inner.IsGroupFooter(position);
			public void Dispose() => inner.Dispose();
		}

		sealed class ReadOnlyStringList(IList<string> list) : ReadOnlyCollection<string>(list) { }

		[Theory]
		[InlineData(3)]
		[InlineData(4)]
		public async Task ForwardingGroupCountTrackingRejectsIndependentReadOnlyFacades(int facade)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new CollectionView { IsGrouped = true, ItemsSource = new[] { new List<string> { "First" } } };
				using var source = new ObservableGroupedSource(view, new MockCollectionChangedNotifier());
				var wrapper = new ForwardingGroupedSource(source, decorateChildren: true, readOnlyGroups: true, facade);

				Assert.False(source.IsForwardedBy(wrapper));
			});
		}

		sealed class ForwardingItemsSource(IItemsViewSource inner) : IItemsViewSource
		{
			public int Count => inner.Count;
			public bool HasHeader { get => inner.HasHeader; set => inner.HasHeader = value; }
			public bool HasFooter { get => inner.HasFooter; set => inner.HasFooter = value; }
			public int GetPosition(object item) => inner.GetPosition(item);
			public object GetItem(int position) => inner.GetItem(position);
			public bool IsHeader(int position) => inner.IsHeader(position);
			public bool IsFooter(int position) => inner.IsFooter(position);
			public void Dispose() => inner.Dispose();
		}

		[Theory]
		[InlineData(false, false, false, false, false, false, 0, 0)]
		[InlineData(false, true, false, false, false, false, 0, 0)]
		[InlineData(true, true, false, false, false, false, 0, 0)]
		[InlineData(false, false, true, false, false, false, 0, 0)]
		[InlineData(false, false, false, true, false, false, 0, 0)]
		[InlineData(false, false, false, true, true, false, 0, 0)]
		[InlineData(false, false, false, true, false, true, 0, 0)]
		[InlineData(false, false, false, true, false, true, 1, 0)]
		[InlineData(false, false, false, true, false, true, 2, 0)]
		[InlineData(false, false, false, true, false, true, 3, 0)]
		[InlineData(false, false, false, true, false, true, 0, 1)]
		[InlineData(false, false, false, true, false, true, 0, 2)]
		public async Task RemovingGroupAfterNativeRefreshThroughInstalledSourceWrapperUsesPublishedCount(
			bool emptyFirstGroup, bool emptyLastGroup, bool initiallyEmpty, bool decorateChildren, bool groupTemplates, bool readOnlyGroups, int listKind, int facade)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				IList<string> first = listKind switch
				{
					1 => new Collection<string>(),
					2 => new StringList(),
					_ => new List<string>(),
				};
				if (!emptyFirstGroup)
					first.Add("First");
				var publishedFirst = listKind == 3 ? new ReadOnlyCollection<string>(first) : first;
				List<string> last = emptyLastGroup ? new() : new() { "Survivor" };
				ObservableCollection<IList<string>> groups = initiallyEmpty ? new() : new() { publishedFirst, last };
				var view = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = groupTemplates ? new DataTemplate(() => new Label()) : null,
					GroupFooterTemplate = groupTemplates ? new DataTemplate(() => new Label()) : null
				};
				var decorations = groupTemplates ? 2 : 0;
				using var adapter = new InstalledSourceWrappingAdapter(view, decorateChildren, readOnlyGroups, facade);
				using var observer = new RemovalObserver();
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					if (initiallyEmpty)
					{
						groups.Add(publishedFirst);
						groups.Add(last);
					}
					first.Add("Added before refresh");
					adapter.NotifyDataSetChanged();
					groups.RemoveAt(0);
					Assert.Equal((0, (emptyFirstGroup ? 1 : 2) + decorations), Assert.Single(observer.Removals));
					Assert.Equal(1, observer.ResetCount);
					Assert.Equal((emptyLastGroup ? 0 : 1) + decorations, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		sealed class StringList : List<string> { }

		[Fact]
		public async Task ForwardingChildDecoratorTracksObservableNonListGroup()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var last = new ObservableEnumerableGroup { "Survivor" };
				var groups = new ObservableCollection<IEnumerable<string>> { first, last };
				var view = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var adapter = new InstalledSourceWrappingAdapter(view, decorateChildren: true);
				using var observer = new RemovalObserver();
				using var insertions = new InsertionObserver();
				adapter.RegisterAdapterDataObserver(observer);
				adapter.RegisterAdapterDataObserver(insertions);
				try
				{
					first.Add("Added before refresh");
					adapter.NotifyDataSetChanged();
					Assert.Equal(3, adapter.ItemCount);

					groups.RemoveAt(0);
					Assert.Equal((0, 2), Assert.Single(observer.Removals));
					Assert.Equal(1, observer.ResetCount);
					Assert.Equal(1, adapter.ItemCount);

					last.Add("Child insertion");
					Assert.Equal((1, 1), Assert.Single(insertions.Insertions));
					Assert.Equal(2, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(insertions);
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		sealed class InstalledSourceWrappingAdapter : GroupableItemsViewAdapter<GroupableItemsView, IGroupableItemsViewSource>
		{
			public InstalledSourceWrappingAdapter(GroupableItemsView view, bool decorateChildren, bool readOnlyGroups = false, int facade = 0) : base(view) =>
				ItemsSource = new ForwardingGroupedSource(ItemsSource, decorateChildren, readOnlyGroups, facade);
		}

		class StableIdGroupedAdapter : GroupableItemsViewAdapter<GroupableItemsView, IGroupableItemsViewSource>
		{
			public StableIdGroupedAdapter(GroupableItemsView itemsView) : base(itemsView)
			{
				HasStableIds = true;
			}

			public RecyclerView.AdapterDataObserver ObserverBeforeGroupTracking { get; set; }

			public override void OnAttachedToRecyclerView(RecyclerView recyclerView)
			{
				if (ObserverBeforeGroupTracking is { } observer)
					RegisterAdapterDataObserver(observer);

				base.OnAttachedToRecyclerView(recyclerView);
			}
		}

		[Theory]
		[InlineData(1, 3, false, true)]
		[InlineData(2, 4, false, true)]
		[InlineData(0, 1, false, true)]
		[InlineData(0, 1, true, true)]
		[InlineData(1, 3, false, false)]
		public async Task RemovingGroupAfterNativeAdapterNotificationsUsesPublishedCount(int inserted, int publishedCount, bool decorated, bool attach)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First", "Second" };
				var groups = new ObservableCollection<List<string>> { first, new() { "Survivor" } };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = decorated ? new DataTemplate(() => new Label()) : null,
					GroupFooterTemplate = decorated ? new DataTemplate(() => new Label()) : null
				};
				var decorationCount = decorated ? 2 : 0;
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new RemovalObserver();
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					if (attach)
						recyclerView.SetAdapter(adapter);
					if (inserted > 0)
					{
						var position = first.Count;
						for (int n = 0; n < inserted; n++)
							first.Add("Added");
						for (int n = 0; n < inserted; n++)
							adapter.NotifyItemInserted(position + n);
					}
					else
					{
						first.RemoveAt(1);
						adapter.NotifyItemRemoved(decorated ? 2 : 1);
						observer.Removals.Clear();
					}

					Assert.Equal(publishedCount + 1 + 2 * decorationCount, adapter.ItemCount);
					groups.RemoveAt(0);
					Assert.Equal((0, publishedCount + decorationCount), Assert.Single(observer.Removals));
					Assert.Equal(1 + decorationCount, adapter.ItemCount);
				}
				finally
				{
					recyclerView.SetAdapter(null);
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public async Task RemovingGroupsAfterNativeRemovalAcrossGroupsUsesPublishedCounts()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First", "Removed" };
				var second = new List<string> { "Removed", "Second" };
				var groups = new ObservableCollection<List<string>> { first, second, new() { "Survivor" } };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new RemovalObserver();
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					recyclerView.SetAdapter(adapter);
					first.RemoveAt(1);
					second.RemoveAt(0);
					adapter.NotifyItemRangeRemoved(1, 2);
					Assert.Equal((1, 2), Assert.Single(observer.Removals));
					observer.Removals.Clear();

					groups.RemoveAt(1);
					groups.RemoveAt(0);
					Assert.Equal(new[] { (1, 1), (0, 1) }, observer.Removals);
					Assert.Equal(1, adapter.ItemCount);
				}
				finally
				{
					recyclerView.SetAdapter(null);
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task RemovingGroupsAfterNativeInsertionAcrossGroupsUsesPublishedCounts(bool emptyGroupBetween, bool split)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var second = new List<string> { "Second" };
				var groups = new ObservableCollection<List<string>> { first, second, new() { "Survivor" } };
				if (emptyGroupBetween)
					groups.Insert(1, new());
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					first.Add("Added to first");
					second.Insert(0, "Added to second");
					if (split)
						second.Insert(1, "Added in second notification");
					adapter.NotifyItemRangeInserted(1, 2);
					if (split)
						adapter.NotifyItemInserted(3);

					groups.Remove(second);
					groups.Remove(first);
					Assert.Equal(new[] { (2, split ? 3 : 2), (0, 2) }, observer.Removals);
					Assert.Equal(1, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task SpanningNativeInsertionDoesNotReconcileAcrossDecorations(bool header, bool footer)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var second = new List<string> { "Second" };
				var groups = new ObservableCollection<List<string>> { first, second };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = header ? new DataTemplate(() => new Label()) : null,
					GroupFooterTemplate = footer ? new DataTemplate(() => new Label()) : null
				};
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				first.Add("Added to first");
				second.Insert(0, "Added to second");
				source.ReconcileNativeGroupCount(2, 2);

				groups.Remove(first);
				// With both decorations, the unassigned insertion starts inside the removed
				// group's published range, so its native coordinates cannot be rebased.
				Assert.Equal(header && footer ? ("Reset", -1, 0) : ("Remove", 0, 2), Assert.Single(notifier.Changes));
				var firstDataRow = header ? 1 : 0;
				Assert.Equal(2 + firstDataRow + (footer ? 1 : 0), source.Count);
				Assert.Equal("Added to second", source.GetItem(firstDataRow));
				Assert.Equal("Second", source.GetItem(firstDataRow + 1));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeAndManagedInsertionsBothPublishGroupCounts(bool reentrant)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var managed = new ObservableEnumerableGroup { "Managed" };
				var published = new List<string> { "Published" };
				var groups = new ObservableCollection<IEnumerable<string>> { managed, published };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var insertions = new InsertionObserver();
				using var removals = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(insertions);
				adapter.RegisterAdapterDataObserver(removals);

				try
				{
					if (reentrant)
					{
						insertions.AfterInsertion = () =>
						{
							insertions.AfterInsertion = null;
							published.Insert(0, "Native");
							adapter.NotifyItemInserted(2);
						};
						managed.Add("Managed insertion");
					}
					else
					{
						RunWhileUiQueueIsBlocked(() => managed.Add("Queued"));
						published.Insert(0, "Native");
						adapter.NotifyItemInserted(1);
						Assert.Equal((1, 1), Assert.Single(insertions.Insertions));
					}

					await collectionView.Dispatcher.DispatchAsync(() =>
					{
						Assert.Equal(new[] { (1, 1), (reentrant ? 2 : 1, 1) }, insertions.Insertions);
						groups.RemoveAt(0);
						groups.RemoveAt(0);
						Assert.Equal(new[] { (0, 2), (0, 2) }, removals.Removals);
					}).WaitAsync(System.TimeSpan.FromSeconds(5));
				}
				finally
				{
					recyclerView.SetAdapter(null);
					adapter.UnregisterAdapterDataObserver(insertions);
					adapter.UnregisterAdapterDataObserver(removals);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ManagedInsertionDistinguishesSilentGrowthFromIdenticalNativeInsertion(bool publishNativeInsertion)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var plain = new List<string> { "Plain" };
				var managed = new ObservableEnumerableGroup();
				var groups = new ObservableCollection<IEnumerable<string>> { plain, managed };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var insertions = new InsertionObserver();
				using var removals = new RemovalObserver();
				adapter.RegisterAdapterDataObserver(insertions);
				adapter.RegisterAdapterDataObserver(removals);

				try
				{
					recyclerView.SetAdapter(adapter);
					if (publishNativeInsertion)
					{
						insertions.AfterInsertion = () =>
						{
							insertions.AfterInsertion = null;
							plain.Add("Native");
							adapter.NotifyItemInserted(1);
						};
					}
					else
						plain.Add("Unreported");

					managed.Add("Managed");
					Assert.Equal(publishNativeInsertion ? new[] { (1, 1), (1, 1) } : new[] { (1, 1) }, insertions.Insertions);

					groups.RemoveAt(0);
					Assert.Equal((0, publishNativeInsertion ? 2 : 1), Assert.Single(removals.Removals));
					Assert.Equal(0, insertions.ResetCount);
				}
				finally
				{
					recyclerView.SetAdapter(null);
					adapter.UnregisterAdapterDataObserver(insertions);
					adapter.UnregisterAdapterDataObserver(removals);
				}
			});
		}

		[Fact]
		public async Task GroupCountsTrackAdapterAttachmentLifetime()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var first = new List<string> { "First" };
				var second = new List<string> { "Second" };
				var groups = new ObservableCollection<IList<string>> { first, second };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var firstView = new RecyclerView(MauiContext.Context);
				using var secondView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new RemovalObserver();
				Assert.True(adapter.HasStableIds);

				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					first.Add("Added before attachment");
					firstView.SetAdapter(adapter);
					secondView.SetAdapter(adapter);
					firstView.SetAdapter(null);
					groups.RemoveAt(0);
					Assert.Equal((0, 2), Assert.Single(observer.Removals));

					observer.Removals.Clear();
					second.Add("Added while attached");
					adapter.NotifyDataSetChanged();
					groups.RemoveAt(0);
					Assert.Equal((0, 2), Assert.Single(observer.Removals));

					secondView.SetAdapter(null);
					adapter.UnregisterAdapterDataObserver(observer);
					try
					{
						await collectionView.Dispatcher.DispatchAsync(() =>
						{
							adapter.HasStableIds = false;
							adapter.HasStableIds = true;
						});
					}
					finally
					{
						adapter.RegisterAdapterDataObserver(observer);
					}

					groups.Add(first);
					first.Add("Added while detached");
					firstView.SetAdapter(adapter);
					observer.Removals.Clear();
					groups.RemoveAt(0);
					Assert.Equal((0, 3), Assert.Single(observer.Removals));
				}
				finally
				{
					firstView.SetAdapter(null);
					secondView.SetAdapter(null);
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false, false)]
		[InlineData(false, false, true, false)]
		[InlineData(true, false, false, false)]
		[InlineData(true, true, false, false)]
		[InlineData(true, false, false, true)]
		public async Task GroupedAdapterCanChangeStableIdsImmediatelyAfterDetachment(
			bool removeObserver, bool drainRegistration, bool notify, bool detachFirst)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new ObservableCollection<List<string>> { new() { "Initial" } }
				};
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				recyclerView.SetAdapter(adapter);

				if (removeObserver)
				{
					using var observer = new InsertionObserver();
					adapter.RegisterAdapterDataObserver(observer);
					void UnregisterAndDetach()
					{
						if (detachFirst)
							recyclerView.SetAdapter(null);
						adapter.UnregisterAdapterDataObserver(observer);
						if (detachFirst)
							ChangeStableIds();
						else
							DetachAndChangeStableIds();
					}

					if (drainRegistration)
						await collectionView.Dispatcher.DispatchAsync(UnregisterAndDetach);
					else
						UnregisterAndDetach();
				}
				else
				{
					if (notify)
						adapter.NotifyDataSetChanged();
					DetachAndChangeStableIds();
				}

				void DetachAndChangeStableIds()
				{
					recyclerView.SetAdapter(null);
					ChangeStableIds();
				}

				void ChangeStableIds()
				{
					adapter.HasStableIds = false;
					Assert.False(adapter.HasStableIds);
				}
			});
		}

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		[InlineData(true, false)]
		public async Task GroupedAdapterCanChangeStableIdsAfterRegisteringAnObserverWhileDetached(bool notify, bool attachFirst)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var group = new List<string> { "item" };
				var view = new CollectionView { IsGrouped = true, ItemsSource = new[] { group } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(view);
				using var attachedObserver = new ChangeObserver();
				using var detachedObserver = new InsertionObserver();
				if (attachFirst)
				{
					recyclerView.SetAdapter(adapter);
					adapter.RegisterAdapterDataObserver(attachedObserver);
					recyclerView.SetAdapter(null);
				}
				adapter.RegisterAdapterDataObserver(detachedObserver);
				if (attachFirst)
					adapter.UnregisterAdapterDataObserver(attachedObserver);
				if (notify)
				{
					detachedObserver.AfterInsertion = () =>
					{
						adapter.UnregisterAdapterDataObserver(detachedObserver);
						adapter.HasStableIds = false;
					};
					group.Insert(0, "new item");
					adapter.NotifyItemInserted(0);
					Assert.Equal((0, 1), Assert.Single(detachedObserver.Insertions));
				}
				else
				{
					adapter.UnregisterAdapterDataObserver(detachedObserver);
					adapter.HasStableIds = false;
				}

				Assert.False(adapter.HasStableIds);
			});
		}

		[Theory]
		[InlineData(NotifyCollectionChangedAction.Reset, false, false)]
		[InlineData(NotifyCollectionChangedAction.Reset, true, false)]
		[InlineData(NotifyCollectionChangedAction.Reset, true, true)]
		[InlineData(NotifyCollectionChangedAction.Remove, false, false)]
		[InlineData(NotifyCollectionChangedAction.Remove, true, false)]
		[InlineData(NotifyCollectionChangedAction.Move, false, false)]
		[InlineData(NotifyCollectionChangedAction.Move, true, false)]
		public async Task DetachedGroupedAdapterCanChangeStableIdsAfterObserverRemovesItself(
			NotifyCollectionChangedAction action, bool attachFirst, bool registerSecondObserver)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var group = new List<string> { "first", "second" };
				var view = new CollectionView { IsGrouped = true, ItemsSource = new[] { group } };
				using var adapter = new StableIdGroupedAdapter(view);
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var observer = new SelfUnregisteringObserver(adapter, canChangeStableIds: true);
				using var second = registerSecondObserver ? new SelfUnregisteringObserver(adapter, canChangeStableIds: false) : null;
				if (attachFirst)
				{
					recyclerView.SetAdapter(adapter);
					recyclerView.SetAdapter(null);
				}
				adapter.RegisterAdapterDataObserver(observer);
				if (second != null)
					adapter.RegisterAdapterDataObserver(second);

				switch (action)
				{
					case NotifyCollectionChangedAction.Reset:
						adapter.NotifyDataSetChanged();
						break;
					case NotifyCollectionChangedAction.Remove:
						group.RemoveAt(0);
						adapter.NotifyItemRemoved(0);
						break;
					case NotifyCollectionChangedAction.Move:
						(group[0], group[1]) = (group[1], group[0]);
						adapter.NotifyItemMoved(0, 1);
						break;
				}

				Assert.Equal(action, Assert.Single(observer.Notifications));
				if (second != null)
					Assert.Equal(action, Assert.Single(second.Notifications));
				adapter.HasStableIds = false;
				Assert.False(adapter.HasStableIds);
			});
		}

		sealed class SelfUnregisteringObserver(StableIdGroupedAdapter adapter, bool canChangeStableIds) : RecyclerView.AdapterDataObserver
		{
			public readonly List<NotifyCollectionChangedAction> Notifications = new();

			public override void OnChanged() => Unregister(NotifyCollectionChangedAction.Reset);
			public override void OnItemRangeRemoved(int positionStart, int itemCount) => Unregister(NotifyCollectionChangedAction.Remove);
			public override void OnItemRangeMoved(int fromPosition, int toPosition, int itemCount) => Unregister(NotifyCollectionChangedAction.Move);

			void Unregister(NotifyCollectionChangedAction action)
			{
				Notifications.Add(action);
				adapter.UnregisterAdapterDataObserver(this);
				if (canChangeStableIds)
					adapter.HasStableIds = false;
				else
					Assert.Throws<Java.Lang.IllegalStateException>(() => adapter.HasStableIds = false);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DetachedGroupedAdapterCanChangeStableIdsAfterObserverRemovesItselfOnChange(bool removeFirstObserver)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var view = new CollectionView { IsGrouped = true, ItemsSource = new[] { new List<string> { "item" } } };
				using var adapter = new StableIdGroupedAdapter(view);
				using var firstObserver = removeFirstObserver ? new ChangeObserver() : null;
				using var observer = new ChangeObserver();
				observer.AfterChange = () =>
				{
					adapter.UnregisterAdapterDataObserver(observer);
					adapter.HasStableIds = false;
				};
				if (firstObserver != null)
					adapter.RegisterAdapterDataObserver(firstObserver);
				adapter.RegisterAdapterDataObserver(observer);
				if (firstObserver != null)
					adapter.UnregisterAdapterDataObserver(firstObserver);

				adapter.NotifyItemChanged(0);

				Assert.Equal((0, 1), Assert.Single(observer.Changes));
				Assert.False(adapter.HasStableIds);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task DetachedGroupedAdapterCanChangeStableIdsInRemainingObserverAfterChange(
			bool removeFirstInCallback, bool registerMiddleObserver)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var view = new CollectionView { IsGrouped = true, ItemsSource = new[] { new List<string> { "item" } } };
				using var adapter = new StableIdGroupedAdapter(view);
				using var firstObserver = new ChangeObserver();
				using var middleObserver = registerMiddleObserver ? new ChangeObserver() : null;
				using var remainingObserver = new ChangeObserver();
				adapter.RegisterAdapterDataObserver(firstObserver);
				if (middleObserver != null)
					adapter.RegisterAdapterDataObserver(middleObserver);
				adapter.RegisterAdapterDataObserver(remainingObserver);
				if (removeFirstInCallback)
					firstObserver.AfterChange = () => adapter.UnregisterAdapterDataObserver(firstObserver);

				await view.Dispatcher.DispatchAsync(() =>
				{
					adapter.NotifyItemChanged(0);
					Assert.True(adapter.HasStableIds);
					Assert.Equal((0, 1), Assert.Single(firstObserver.Changes));
					Assert.Equal((0, 1), Assert.Single(remainingObserver.Changes));

					if (!removeFirstInCallback)
						adapter.UnregisterAdapterDataObserver(firstObserver);
					if (middleObserver != null)
					{
						Assert.Equal((0, 1), Assert.Single(middleObserver.Changes));
						adapter.UnregisterAdapterDataObserver(middleObserver);
					}
					remainingObserver.AfterChange = () =>
					{
						adapter.UnregisterAdapterDataObserver(remainingObserver);
						adapter.HasStableIds = false;
					};
					adapter.NotifyItemChanged(0);

					Assert.Single(firstObserver.Changes);
					if (middleObserver != null)
						Assert.Single(middleObserver.Changes);
					Assert.Equal(new[] { (0, 1), (0, 1) }, remainingObserver.Changes);
					Assert.False(adapter.HasStableIds);
				});
			});
		}

		[Fact]
		public async Task GroupedAdapterHonorsNoReentrySwitchBeforeFirstAttachment()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string switchName = "Microsoft.Maui.Controls.Android.AssumeNoReentrantGroupedAdapterDetachment";
				System.AppContext.TryGetSwitch(switchName, out var previousValue);
				try
				{
					System.AppContext.SetSwitch(switchName, true);
					var view = new CollectionView { IsGrouped = true, ItemsSource = new[] { new List<string> { "item" } } };
					using var adapter = new StableIdGroupedAdapter(view);
					using var observer = new ChangeObserver();
					adapter.RegisterAdapterDataObserver(observer);
					try
					{
						adapter.NotifyItemChanged(0);
						Assert.Equal((0, 1), Assert.Single(observer.Changes));
					}
					finally
					{
						adapter.UnregisterAdapterDataObserver(observer);
					}
					adapter.HasStableIds = false;
					Assert.False(adapter.HasStableIds);
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previousValue);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, true)]
		[InlineData(true, true, false)]
		[InlineData(true, true, true)]
		public async Task GroupedAdapterSubclassDetachmentHonorsCompatibilitySwitch(bool synchronousCleanup, bool notify, bool assumeNoReentrancy)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				const string switchName = "Microsoft.Maui.Controls.Android.UseSynchronousGroupedAdapterSubclassDetachment";
				const string assumptionSwitch = "Microsoft.Maui.Controls.Android.AssumeNoReentrantGroupedAdapterDetachment";
				var previousValue = !System.AppContext.TryGetSwitch(switchName, out var synchronous) || synchronous;
				var previousAssumption = System.AppContext.TryGetSwitch(assumptionSwitch, out var enabled) && enabled;
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new ObservableCollection<List<string>> { new() { "Initial" } }
				};
				using var recyclerView = new CustomDetachmentRecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);

				System.AppContext.SetSwitch(switchName, synchronousCleanup);
				System.AppContext.SetSwitch(assumptionSwitch, assumeNoReentrancy);
				try
				{
					recyclerView.SetAdapter(adapter);
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previousValue);
					System.AppContext.SetSwitch(assumptionSwitch, previousAssumption);
				}

				if (notify)
					adapter.NotifyItemChanged(0);
				recyclerView.SetAdapter(null);
				if (!synchronousCleanup)
				{
					Assert.Throws<Java.Lang.IllegalStateException>(() => adapter.HasStableIds = false);
					await collectionView.Dispatcher.DispatchAsync(() => adapter.HasStableIds = false);
				}
				else
				{
					adapter.HasStableIds = false;
				}
				Assert.False(adapter.HasStableIds);
			});
		}

		sealed class CustomDetachmentRecyclerView(global::Android.Content.Context context) : RecyclerView(context);

		[Fact]
		public async Task GroupedAdapterCanChangeStableIdsImmediatelyAfterSubclassDetaches()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				using var recyclerView = new CustomDetachmentRecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new ObservableCollection<List<string>> { new() { "Initial" } },
				});
				recyclerView.SetAdapter(adapter);
				recyclerView.SetAdapter(null);

				adapter.HasStableIds = false;
				Assert.False(adapter.HasStableIds);
			});
		}

		[Fact]
		public async Task FirstObserverAfterDeferredDetachmentUsesCurrentGroupCounts()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A" };
				var groups = new ObservableCollection<List<string>> { first, new() { "B" } };
				using var recyclerView = new CustomDetachmentRecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				recyclerView.SetAdapter(null);
				first.Add("X");
				adapter.NotifyItemInserted(1);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					groups.RemoveAt(0);
					Assert.Equal((0, 2), Assert.Single(observer.Removals));
					Assert.Equal(0, observer.ResetCount);
					Assert.Equal(1, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false, false, true)]
		[InlineData(false, false, true, false, true)]
		[InlineData(true, false, true, false, true)]
		[InlineData(true, true, false, false, true)]
		[InlineData(true, true, true, false, true)]
		[InlineData(true, false, true, true, true)]
		[InlineData(true, true, false, true, true)]
		[InlineData(true, true, true, true, true)]
		[InlineData(true, true, true, true, false)]
		[InlineData(false, true, true, true, false)]
		public async Task GroupedAdapterReuseAfterNotificationHonorsDetachmentCompatibilitySwitch(
			bool subclass, bool subclassOptIn, bool assumeNoReentrancy, bool detachFirst, bool synchronousCleanup)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				const string switchName = "Microsoft.Maui.Controls.Android.AssumeNoReentrantGroupedAdapterDetachment";
				const string subclassSwitch = "Microsoft.Maui.Controls.Android.UseSynchronousGroupedAdapterSubclassDetachment";
				const string synchronousSwitch = "Microsoft.Maui.Controls.Android.UseSynchronousGroupedAdapterDetachment";
				var previousValue = System.AppContext.TryGetSwitch(switchName, out var enabled) && enabled;
				var previousSubclassValue = !System.AppContext.TryGetSwitch(subclassSwitch, out var synchronousSubclass) || synchronousSubclass;
				var previousSynchronousValue = !System.AppContext.TryGetSwitch(synchronousSwitch, out var synchronous) || synchronous;
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new ObservableCollection<List<string>> { new() { "Initial" } }
				};
				using var recyclerView = subclass ? new CustomDetachmentRecyclerView(MauiContext.Context) : new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new ChangeObserver();
				System.AppContext.SetSwitch(switchName, assumeNoReentrancy);
				System.AppContext.SetSwitch(subclassSwitch, subclassOptIn);
				System.AppContext.SetSwitch(synchronousSwitch, synchronousCleanup);
				try
				{
					recyclerView.SetAdapter(adapter);
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previousValue);
					System.AppContext.SetSwitch(subclassSwitch, previousSubclassValue);
					System.AppContext.SetSwitch(synchronousSwitch, previousSynchronousValue);
				}

				adapter.RegisterAdapterDataObserver(observer);
				await collectionView.Dispatcher.DispatchAsync(() =>
				{
					try
					{
						adapter.NotifyItemChanged(0);
						Assert.Equal((0, 1), Assert.Single(observer.Changes));
					}
					finally
					{
						if (detachFirst)
							recyclerView.SetAdapter(null);
						adapter.UnregisterAdapterDataObserver(observer);
						if (!detachFirst)
							recyclerView.SetAdapter(null);
					}

					if (synchronousCleanup && (!subclass || subclassOptIn))
						adapter.HasStableIds = false;
					else
						Assert.Throws<Java.Lang.IllegalStateException>(() => adapter.HasStableIds = false);
				});
				await collectionView.Dispatcher.DispatchAsync(() =>
				{
					adapter.HasStableIds = false;
					Assert.False(adapter.HasStableIds);
				});
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GroupedAdapterCanDetachFromObserverThatUnregistersItself(bool synchronousCleanup)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var group = new List<string> { "Initial" };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new ObservableCollection<List<string>> { group }
				};
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var observer = new InsertionObserver();
				using var adapter = new StableIdGroupedAdapter(collectionView);
				const string switchName = "Microsoft.Maui.Controls.Android.UseSynchronousGroupedAdapterDetachment";
				var previousValue = !System.AppContext.TryGetSwitch(switchName, out var synchronous) || synchronous;
				System.AppContext.SetSwitch(switchName, synchronousCleanup);
				try
				{
					if (!synchronousCleanup)
						adapter.ObserverBeforeGroupTracking = observer;
					recyclerView.SetAdapter(adapter);
					if (synchronousCleanup)
						adapter.RegisterAdapterDataObserver(observer);
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previousValue);
				}
				var registered = true;
				try
				{
					observer.AfterInsertion = () =>
					{
						adapter.UnregisterAdapterDataObserver(observer);
						registered = false;
						recyclerView.SetAdapter(null);
					};
					group.Add("Inserted");
					adapter.NotifyItemInserted(1);
					Assert.Single(observer.Insertions);
					Assert.Null(recyclerView.GetAdapter());
				}
				finally
				{
					recyclerView.SetAdapter(null);
					if (registered)
						adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(true, false, false, true)]
		[InlineData(false, false, false, true)]
		[InlineData(true, true, false, true)]
		[InlineData(false, true, false, true)]
		[InlineData(true, false, true, true)]
		[InlineData(false, false, true, true)]
		[InlineData(true, false, true, false)]
		public async Task GroupedAdapterCanChangeStableIdsInLastObserverAfterDetaching(
			bool registerBeforeAttach, bool reattach, bool subclass, bool synchronousSubclassCleanup)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new List<string> { "Initial" };
				var view = new CollectionView { IsGrouped = true, ItemsSource = new ObservableCollection<List<string>> { group } };
				using var recyclerView = subclass ? new CustomDetachmentRecyclerView(MauiContext.Context) : new RecyclerView(MauiContext.Context);
				using var observer = new InsertionObserver();
				using var adapter = new StableIdGroupedAdapter(view);
				if (reattach)
				{
					recyclerView.SetAdapter(adapter);
					recyclerView.SetAdapter(null);
				}
				if (registerBeforeAttach)
					adapter.RegisterAdapterDataObserver(observer);
				const string subclassSwitch = "Microsoft.Maui.Controls.Android.UseSynchronousGroupedAdapterSubclassDetachment";
				var previousSubclassCleanup = !System.AppContext.TryGetSwitch(subclassSwitch, out var synchronous) || synchronous;
				System.AppContext.SetSwitch(subclassSwitch, synchronousSubclassCleanup);
				try
				{
					recyclerView.SetAdapter(adapter);
				}
				finally
				{
					System.AppContext.SetSwitch(subclassSwitch, previousSubclassCleanup);
				}
				if (!registerBeforeAttach)
					adapter.RegisterAdapterDataObserver(observer);
				var registered = true;
				var canChangeStableIds = registerBeforeAttach && (!subclass || synchronousSubclassCleanup);
				try
				{
					await view.Dispatcher.DispatchAsync(() =>
					{
						observer.AfterInsertion = () =>
						{
							adapter.UnregisterAdapterDataObserver(observer);
							registered = false;
							recyclerView.SetAdapter(null);
							if (canChangeStableIds)
								adapter.HasStableIds = false;
							else
								Assert.Throws<Java.Lang.IllegalStateException>(() => adapter.HasStableIds = false);
						};
						group.Add("Inserted");
						adapter.NotifyItemInserted(1);
						Assert.Single(observer.Insertions);
						Assert.Null(recyclerView.GetAdapter());
						Assert.Equal(!canChangeStableIds, adapter.HasStableIds);
					});
				}
				finally
				{
					recyclerView.SetAdapter(null);
					if (registered)
						adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public async Task GroupedAdapterCanChangeStableIdsWhenLastChangeObserverDetachesBeforeUnregistering()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var view = new CollectionView { IsGrouped = true, ItemsSource = new[] { new List<string> { "item" } } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(view);
				using var observer = new ChangeObserver();
				adapter.RegisterAdapterDataObserver(observer);
				recyclerView.SetAdapter(adapter);
				var registered = true;
				try
				{
					await view.Dispatcher.DispatchAsync(() =>
					{
						observer.AfterChange = () =>
						{
							recyclerView.SetAdapter(null);
							adapter.UnregisterAdapterDataObserver(observer);
							registered = false;
							adapter.HasStableIds = false;
						};
						adapter.NotifyItemChanged(0);
						Assert.Equal((0, 1), Assert.Single(observer.Changes));
						Assert.False(adapter.HasStableIds);
					});
				}
				finally
				{
					recyclerView.SetAdapter(null);
					if (registered)
						adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GroupedAdapterReattachmentWithRetiredObserversOnlyReusesStableIdsFromFinalObserver(bool registerBeforeAttach)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new List<string> { "Initial" };
				var view = new CollectionView { IsGrouped = true, ItemsSource = new ObservableCollection<List<string>> { group } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var observer = new InsertionObserver();
				using var adapter = new StableIdGroupedAdapter(view);
				if (registerBeforeAttach)
					adapter.RegisterAdapterDataObserver(observer);
				recyclerView.SetAdapter(adapter);
				if (!registerBeforeAttach)
					adapter.RegisterAdapterDataObserver(observer);
				var registered = true;
				try
				{
					recyclerView.SetAdapter(null);
					recyclerView.SetAdapter(adapter);
					observer.AfterInsertion = () =>
					{
						adapter.UnregisterAdapterDataObserver(observer);
						registered = false;
						recyclerView.SetAdapter(null);
						if (registerBeforeAttach)
							adapter.HasStableIds = false;
						else
							Assert.Throws<Java.Lang.IllegalStateException>(() => adapter.HasStableIds = false);
					};
					group.Add("Inserted");
					adapter.NotifyItemInserted(1);
					Assert.Equal((1, 1), Assert.Single(observer.Insertions));
					if (!registerBeforeAttach)
						await view.Dispatcher.DispatchAsync(() => adapter.HasStableIds = false);
					Assert.False(adapter.HasStableIds);
				}
				finally
				{
					recyclerView.SetAdapter(null);
					if (registered)
						adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false, false, false, false)]
		[InlineData(false, true, false, false, false, false)]
		[InlineData(true, false, false, false, false, false)]
		[InlineData(true, true, false, false, false, false)]
		[InlineData(true, false, true, false, false, false)]
		[InlineData(true, false, true, true, false, false)]
		[InlineData(true, false, true, false, true, false)]
		[InlineData(true, false, true, false, true, true)]
		[InlineData(true, false, false, false, true, true)]
		public async Task DetachedGroupedAdapterDisposesSynchronouslyWithoutPossibleTraversal(
			bool notify, bool assumeNoReentrancy, bool registerBeforeAttach, bool disposeInLastCallback, bool removeOtherObserver,
			bool removeInsideCallback)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				const string switchName = "Microsoft.Maui.Controls.Android.AssumeNoReentrantDetachedGroupedAdapterDisposal";
				System.AppContext.TryGetSwitch(switchName, out var previousValue);
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var observer = new ChangeObserver();
				using var otherObserver = removeOtherObserver ? new ChangeObserver() : null;
				var view = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new ObservableCollection<List<string>> { new() { "Initial" } }
				};
				using var adapter = new StableIdGroupedAdapter(view);
				if (registerBeforeAttach)
					adapter.RegisterAdapterDataObserver(observer);
				recyclerView.SetAdapter(adapter);
				if (!registerBeforeAttach)
					adapter.RegisterAdapterDataObserver(observer);
				if (otherObserver != null)
					adapter.RegisterAdapterDataObserver(otherObserver);
				try
				{
					await view.Dispatcher.DispatchAsync(() =>
					{
						System.AppContext.SetSwitch(switchName, assumeNoReentrancy);
						if (disposeInLastCallback)
							observer.AfterChange = DetachAndDispose;
						if (removeInsideCallback)
							otherObserver.AfterChange = () => adapter.UnregisterAdapterDataObserver(otherObserver);
						if (notify)
						{
							adapter.NotifyItemChanged(0);
							Assert.Equal((0, 1), Assert.Single(observer.Changes));
						}
						if (!disposeInLastCallback)
						{
							if (otherObserver != null)
							{
								Assert.Equal((0, 1), Assert.Single(otherObserver.Changes));
								if (!removeInsideCallback)
									adapter.UnregisterAdapterDataObserver(otherObserver);
							}
							DetachAndDispose();
						}
					});
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previousValue);
					if (adapter.PeerReference.IsValid)
						adapter.UnregisterAdapterDataObserver(observer);
				}

				void DetachAndDispose()
				{
					recyclerView.SetAdapter(null);
					adapter.Dispose();
					Assert.False(adapter.PeerReference.IsValid);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		public async Task AdapterCanDetachInsideNativeInsertionCallback(bool dispose, bool reattach)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new List<string> { "Initial" };
				var groups = new ObservableCollection<List<string>> { group };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new InsertionObserver();
				using var removals = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				adapter.RegisterAdapterDataObserver(removals);
				try
				{
					observer.AfterInsertion = () =>
					{
						observer.AfterInsertion = null;
						recyclerView.SetAdapter(null);
						if (dispose)
						{
							// Java.Interop releases the peer as soon as Dispose returns, even inside a callback.
							adapter.Dispose();
							Assert.False(adapter.PeerReference.IsValid);
						}
					};
					group.Add("Inserted");
					adapter.NotifyItemInserted(1);
					Assert.NotEmpty(observer.Insertions);
					Assert.Null(recyclerView.GetAdapter());

					if (!dispose)
					{
						if (reattach)
						{
							recyclerView.SetAdapter(adapter);
							Assert.Same(adapter, recyclerView.GetAdapter());
						}

						await collectionView.Dispatcher.DispatchAsync(() =>
						{
							group.Add("Inserted after detachment");
							adapter.NotifyItemInserted(2);
							groups.RemoveAt(0);
							Assert.Equal((0, 3), Assert.Single(removals.Removals));
							Assert.Equal(0, removals.ResetCount);
						}).WaitAsync(System.TimeSpan.FromSeconds(5));
					}
				}
				finally
				{
					if (!dispose)
					{
						adapter.UnregisterAdapterDataObserver(removals);
						adapter.UnregisterAdapterDataObserver(observer);
					}
					recyclerView.SetAdapter(null);
				}

				if (dispose)
				{
					// Group-count cleanup queued during disposal must not touch the released peer.
					await collectionView.Dispatcher.DispatchAsync(() =>
						Assert.False(adapter.PeerReference.IsValid)).WaitAsync(System.TimeSpan.FromSeconds(5));
				}
			});
		}

		[Fact]
		public async Task DisposingAttachedAdapterInsideNotificationDoesNotCrashDeferredCleanup()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new List<string> { "Initial" };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new ObservableCollection<List<string>> { group },
				};
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var observer = new InsertionObserver();
				using var adapter = new StableIdGroupedAdapter(collectionView);
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				observer.AfterInsertion = () =>
				{
					observer.AfterInsertion = null;
					// Disposing while attached defers group-count cleanup, but Java.Interop
					// releases the peer as soon as Dispose returns.
					adapter.Dispose();
					Assert.False(adapter.PeerReference.IsValid);
				};

				group.Add("Inserted");
				adapter.NotifyItemInserted(1);

				await collectionView.Dispatcher.DispatchAsync(() =>
					Assert.False(adapter.PeerReference.IsValid)).WaitAsync(System.TimeSpan.FromSeconds(5));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GroupCountsArePublishedBeforeReentrantRemoval(bool reattach)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var groups = new ObservableCollection<List<string>> { first, new() { "Survivor" } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var insertions = new InsertionObserver();
				using var removals = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.NotifyDataSetChanged();
				adapter.RegisterAdapterDataObserver(insertions);
				adapter.RegisterAdapterDataObserver(removals);
				try
				{
					if (reattach)
					{
						recyclerView.SetAdapter(null);
						recyclerView.SetAdapter(adapter);
					}
					insertions.AfterInsertion = () => groups.RemoveAt(0);

					first.Add("Inserted");
					adapter.NotifyItemInserted(1);

					Assert.Equal((0, 2), Assert.Single(removals.Removals));
					Assert.Equal(0, removals.ResetCount);
					Assert.Equal(1, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(removals);
					adapter.UnregisterAdapterDataObserver(insertions);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(0, 0, 1, false)]
		[InlineData(0, 0, 1, true)]
		[InlineData(1, 0, 1, false)]
		[InlineData(1, 0, 1, true)]
		[InlineData(0, 1, 2, false)]
		[InlineData(0, 1, 2, true)]
		[InlineData(2, 0, 1, false)]
		[InlineData(2, 0, 1, true)]
		public async Task MovingGroupAfterUnobservedSizeChangeRefreshesAdapter(int changedGroupIndex, int oldIndex, int newIndex, bool grow)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var groups = new ObservableCollection<List<string>>
				{
					new() { "First" },
					new() { "Second" },
					new() { "Third" }
				};
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				if (grow)
					groups[changedGroupIndex].Add("Added");
				else
					groups[changedGroupIndex].Clear();
				groups.Move(oldIndex, newIndex);

				Assert.Equal(("Reset", -1, 0), Assert.Single(notifier.Changes));
				var expected = groups.SelectMany(group => group).ToArray();
				Assert.Equal(expected.Length, source.Count);
				for (int n = 0; n < expected.Length; n++)
					Assert.Equal(expected[n], source.GetItem(n));
			});
		}

		[Theory]
		[InlineData(0, true)]
		[InlineData(1, false)]
		[InlineData(1, true)]
		[InlineData(2, false)]
		public async Task MovingGroupsRefreshesEnumerableSnapshot(int updatedCount, bool outsideMove)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var snapshot = new Queue<string>(new[] { "Old" });
				var groups = new ObservableCollection<IEnumerable<string>>
				{
					new List<string> { "First" },
					outsideMove ? new List<string> { "Second" } : snapshot,
					outsideMove ? snapshot : new List<string> { "Last" }
				};
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				snapshot.Dequeue();
				if (updatedCount > 0)
					snapshot.Enqueue("New");
				if (updatedCount > 1)
					snapshot.Enqueue("Another");
				groups.Move(1, 0);

				var expected = groups.SelectMany(group => group).ToArray();
				Assert.Equal(expected.Length, source.Count);
				Assert.Equal(expected, Enumerable.Range(0, source.Count).Select(index => (string)source.GetItem(index)));
				Assert.Equal(updatedCount != 1 ? ("Reset", -1, 0) : ("Change", 0, outsideMove ? 3 : 2), Assert.Single(notifier.Changes));
			});
		}

		[Theory]
		[InlineData(true, 0)]
		[InlineData(true, 1)]
		[InlineData(true, 2)]
		[InlineData(false, 0)]
		[InlineData(false, 1)]
		[InlineData(false, 2)]
		public async Task AddingOrRemovingGroupRefreshesSurvivingEnumerableSnapshot(bool add, int updatedCount)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var snapshot = new Queue<string>(new[] { "Old" });
				var other = new List<string> { "Other" };
				var groups = new ObservableCollection<IEnumerable<string>> { snapshot };
				if (!add)
					groups.Insert(0, other);

				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier) { HasHeader = true };
				Assert.Equal("Old", source.GetItem(add ? 1 : 2));

				snapshot.Dequeue();
				if (updatedCount > 0)
					snapshot.Enqueue("New");
				if (updatedCount > 1)
					snapshot.Enqueue("Another");
				if (add)
					groups.Insert(0, other);
				else
					groups.RemoveAt(0);

				var expected = groups.SelectMany(group => group).ToArray();
				Assert.Equal(expected.Length + 1, source.Count);
				Assert.Equal(expected, Enumerable.Range(1, expected.Length).Select(index => (string)source.GetItem(index)));
				if (updatedCount == 1)
				{
					Assert.Equal(new[] { (add ? "Insert" : "Remove", 1, 1), ("Change", add ? 2 : 1, 1) }, notifier.Changes);
				}
				else
				{
					Assert.Equal(("Reset", -1, 0), Assert.Single(notifier.Changes));
				}

				notifier.Changes.Clear();
				groups.Remove(snapshot);
				if (updatedCount == 0 && add)
					Assert.Empty(notifier.Changes);
				else if (updatedCount == 0)
					Assert.Equal(("Reset", -1, 0), Assert.Single(notifier.Changes));
				else
					Assert.Equal(("Remove", add ? 2 : 1, updatedCount), Assert.Single(notifier.Changes));
			});
		}

		[Theory]
		[InlineData(true, false, true, true)]
		[InlineData(false, false, true, true)]
		[InlineData(true, true, true, true)]
		[InlineData(false, true, true, true)]
		[InlineData(true, true, true, false)]
		[InlineData(false, true, true, false)]
		[InlineData(true, true, false, true)]
		[InlineData(false, true, false, true)]
		public async Task OuterGroupChangeRebindsOnlyWhenSnapshotRowChanges(
			bool add, bool replaceWithEqualRow, bool templated, bool rebind)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var original = new SnapshotRow(1);
				var snapshot = new Queue<SnapshotRow>(new[] { original });
				var other = new[] { new SnapshotRow(2) };
				var groups = new ObservableCollection<IEnumerable<SnapshotRow>> { snapshot };
				if (!add)
					groups.Add(other);

				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemTemplate = templated ? new DataTemplate(static () => new Label()) : null,
				};
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				var expectedRow = original;
				if (replaceWithEqualRow)
				{
					snapshot.Dequeue();
					expectedRow = new SnapshotRow(1);
					snapshot.Enqueue(expectedRow);
				}

				const string refreshSwitch = "Microsoft.Maui.Controls.Android.RefreshRematerializedTemplatedGroupRows";
				System.AppContext.TryGetSwitch(refreshSwitch, out var previousRefresh);
				try
				{
					System.AppContext.SetSwitch(refreshSwitch, rebind);
					if (add)
						groups.Add(other);
					else
						groups.RemoveAt(1);
				}
				finally
				{
					System.AppContext.SetSwitch(refreshSwitch, previousRefresh);
				}

				var outerChange = (add ? "Insert" : "Remove", 1, 1);
				if (replaceWithEqualRow && templated && rebind)
					Assert.Equal(new[] { outerChange, ("Change", 0, 1) }, notifier.Changes);
				else
					Assert.Equal(outerChange, Assert.Single(notifier.Changes));
				Assert.Same(expectedRow, source.GetItem(0));
			});
		}

		sealed record SnapshotRow(int Id);

		[Fact]
		public async Task SnapshotRefreshPublishesRedistributedGroupCounts()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var firstSnapshot = new Queue<string>(["Old first"]);
				var first = new List<string> { "a", "b" };
				var second = new List<string> { "c" };
				var lastSnapshot = new Queue<string>(["Old last"]);
				var groups = new ObservableCollection<IEnumerable<string>> { firstSnapshot, first, second, lastSnapshot };
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var insertions = new InsertionObserver();
				using var changes = new ChangeObserver();
				using var removals = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(insertions);
				adapter.RegisterAdapterDataObserver(changes);
				adapter.RegisterAdapterDataObserver(removals);
				try
				{
					firstSnapshot.Dequeue();
					firstSnapshot.Enqueue("New first");
					lastSnapshot.Dequeue();
					lastSnapshot.Enqueue("New last");
					second.Add(first[1]);
					first.RemoveAt(1);

					groups.Add(new List<string> { "d" });
					Assert.Equal((5, 1), Assert.Single(insertions.Insertions));
					Assert.Equal((0, 5), Assert.Single(changes.Changes));
					groups.Remove(first);
					Assert.Equal((1, 1), Assert.Single(removals.Removals));
					Assert.Equal(0, removals.ResetCount);
					Assert.Equal(5, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(removals);
					adapter.UnregisterAdapterDataObserver(changes);
					adapter.UnregisterAdapterDataObserver(insertions);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData("single", "Insert", 1, 1)]
		[InlineData("range", "Insert", 1, 2)]
		[InlineData("repeated", "Insert", 0, 1)]
		[InlineData("repeated range", "Insert", 0, 2)]
		[InlineData("repeated after distinct group", "Insert", 2, 1)]
		[InlineData("inconsistent", "Reset", -1, 0)]
		[InlineData("inconsistent existing group", "Reset", -1, 0)]
		[InlineData("interleaved scalar", "Reset", -1, 0)]
		public async Task AddingIndexlessGroupsUsesInsertionOnlyForConsistentRange(string scenario, string action, int index, int count)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var repeatedAfterDistinctGroup = scenario == "repeated after distinct group";
				var added = repeatedAfterDistinctGroup || scenario is "repeated" or "repeated range"
					? first : new List<string> { "Added" };
				var groups = new IndexlessGroupCollection { first };
				if (repeatedAfterDistinctGroup)
					groups.Add(new List<string> { "Middle" });
				if (scenario == "interleaved scalar")
					groups.Add("ignored");
				var last = new List<string> { "Last" };
				groups.Add(last);
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				IEnumerable<string>[] inserted = scenario switch
				{
					"range" => [added, new List<string> { "Another" }],
					"repeated range" => [added, added],
					_ => [added]
				};
				var insertionIndex = repeatedAfterDistinctGroup ? 2 : 1;
				groups.InsertWithoutIndex(insertionIndex, inserted, scenario switch
				{
					"inconsistent" => new object[] { new List<string> { "Unexpected" } },
					"inconsistent existing group" => new object[] { last },
					_ => null
				});

				Assert.Equal((action, index, count), Assert.Single(notifier.Changes));
				Assert.Equal(added[0], source.GetItem(insertionIndex));
				Assert.Equal("Last", source.GetItem(source.Count - 1));
			});
		}

		[Fact]
		public async Task ObsoleteIndexlessAdditionFindsNoMatchWithoutRescanningRepeatedGroups()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				const int groupCount = 512;
				const int rangeLength = 256;
				var repeated = new List<string> { "Repeated" };
				var obsolete = new List<string> { "Replaced before notification" };
				var groups = new IndexlessGroupCollection();
				for (int n = 0; n < groupCount; n++)
					groups.Add(repeated);

				var notifier = new MockCollectionChangedNotifier();
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var source = new ObservableGroupedSource(collectionView, notifier);
				var added = Enumerable.Repeat<IEnumerable<string>>(repeated, rangeLength).ToArray();
				added[^1] = obsolete;
				var reported = new IndexReadCountingRange(added.Cast<object>().ToList());
				RunWhileUiQueueIsBlocked(() =>
				{
					groups.InsertWithoutIndex(0, added, reported);
					groups.ReplaceWithoutIndex(rangeLength - 1, repeated);
				});
				Assert.Empty(notifier.Changes);
				await collectionView.Dispatcher.DispatchAsync(() => { }).WaitAsync(System.TimeSpan.FromSeconds(10));

				Assert.Equal(2, notifier.Changes.Count);
				Assert.All(notifier.Changes, change => Assert.Equal(("Reset", -1, 0), change));
				Assert.Equal(groupCount + rangeLength, source.Count);
				Assert.InRange(reported.IndexReads, 1, (groupCount + rangeLength) * 8);
			});
		}

		sealed class IndexlessGroupCollection : ObservableCollection<object>
		{
			public void InsertWithoutIndex(int index, IEnumerable<string>[] groups, IList reportedGroups = null) =>
				InsertGroups(index, groups, reportedGroups, indexed: false);

			public void InsertGroups(int index, IEnumerable<string>[] groups, IList reportedGroups = null, bool indexed = true)
			{
				var start = indexed ? index : -1;
				foreach (var group in groups)
					Items.Insert(index++, group);

				reportedGroups ??= groups;
				OnCollectionChanged(reportedGroups.Count == 1
					? new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, reportedGroups[0], start)
					: new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, reportedGroups, start));
			}

			public void RefreshWithoutIndex(object group, object oldGroup = null) =>
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, group, oldGroup ?? group));

			public void RefreshRangeWithoutIndex(IList groups) =>
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, groups, groups));

			public void ReplaceWithoutIndex(int index, object group)
			{
				var oldGroup = Items[index];
				Items[index] = group;
				RefreshWithoutIndex(group, oldGroup);
			}

			public void ReplaceRangeWithoutIndex(int index, IList oldGroups, IList newGroups)
			{
				for (int n = 0; n < newGroups.Count; n++)
					Items[index + n] = newGroups[n];
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, newGroups, oldGroups));
			}

			public void MoveGroups(int from, int to, int count)
			{
				var moved = new object[count];
				for (int n = 0; n < count; n++)
				{
					moved[n] = Items[from];
					Items.RemoveAt(from);
				}
				for (int n = 0; n < count; n++)
					Items.Insert(to + n, moved[n]);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, (IList)moved, to, from));
			}

			public void RemoveGroups(int index, int count)
			{
				var removed = new object[count];
				for (int n = 0; n < count; n++)
				{
					removed[n] = Items[index];
					Items.RemoveAt(index);
				}
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, (IList)removed, index));
			}
		}

		[Theory]
		[InlineData("same size", "Change", 1, 1)]
		[InlineData("grew", "Reset", -1, 0)]
		[InlineData("stale identity", "Reset", -1, 0)]
		public async Task IndexlessGroupRefreshUsesRangeChangeOnlyForUnambiguousEqualSize(string scenario, string action, int index, int count)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var group = new List<string> { "Old" };
				var groups = new IndexlessGroupCollection { new List<string> { "Prefix" }, group };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);

				group[0] = "New";
				if (scenario == "grew")
					group.Add("Added");
				groups.RefreshWithoutIndex(group, scenario == "stale identity" ? new List<string> { "Stale" } : null);

				Assert.Equal((action, index, count), Assert.Single(notifier.Changes));
				Assert.Equal("New", source.GetItem(1));
			});
		}

		[Theory]
		[InlineData(false, false, false, false)]
		[InlineData(true, false, false, false)]
		[InlineData(false, true, false, false)]
		[InlineData(true, true, false, false)]
		[InlineData(true, true, true, false)]
		[InlineData(false, false, false, true)]
		[InlineData(true, false, false, true)]
		[InlineData(false, true, false, true)]
		[InlineData(true, true, false, true)]
		public async Task IndexlessRepeatedGroupRefreshPreservesFirstRangeObserverCallbackUnlessOptedOut(bool enabled, bool replaceReference, bool legacy, bool hasHeader)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string switchName = "Microsoft.Maui.Controls.Android.UseStrictIndexlessGroupRefresh";
				const string legacySwitch = "Microsoft.Maui.Controls.Android.UseLegacyIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(switchName, out var previousValue);
				System.AppContext.TryGetSwitch(legacySwitch, out var previousLegacy);
				var group = new List<string> { "Unchanged" };
				var replacement = new List<string> { group[0] };
				var groups = replaceReference
					? new IndexlessGroupCollection { group, replacement, group }
					: new IndexlessGroupCollection { group, group };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups, Header = hasHeader ? "Header" : null };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					System.AppContext.SetSwitch(switchName, enabled);
					System.AppContext.SetSwitch(legacySwitch, legacy);
					if (replaceReference)
						groups.ReplaceWithoutIndex(0, replacement);
					else
						groups.RefreshWithoutIndex(group);

					var rangeChanged = !enabled;
					if (rangeChanged)
						Assert.Equal((hasHeader ? 1 : 0, 1), Assert.Single(observer.Changes));
					else
						Assert.Empty(observer.Changes);
					Assert.Equal(rangeChanged ? 0 : 1, observer.ResetCount);
					Assert.Equal(groups.Count + (hasHeader ? 1 : 0), adapter.ItemCount);
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previousValue);
					System.AppContext.SetSwitch(legacySwitch, previousLegacy);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task IndexlessRangeRefreshFindsRepeatedPrefixAndPreservesSafeOverlappingMatches(bool ambiguous)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var repeated = new List<string> { "Repeated" };
				var last = new List<string> { "Last" };
				var groups = new IndexlessGroupCollection();
				const int groupCount = 512;
				const int rangeLength = 256;
				for (int n = 0; n < groupCount; n++)
					groups.Add(repeated);
				groups.Add(last);
				var refreshed = new IndexReadCountingRange(Enumerable.Repeat<object>(repeated, rangeLength).ToList());
				if (!ambiguous)
					refreshed[^1] = last;

				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);
				groups.RefreshRangeWithoutIndex(refreshed);

				Assert.Equal(ambiguous ? ("Change", 0, rangeLength * 2) : ("Change", groupCount + 1 - rangeLength, rangeLength),
					Assert.Single(notifier.Changes));
				if (!ambiguous)
					Assert.InRange(refreshed.IndexReads, 1, groupCount * 8);
			});
		}

		sealed class IndexReadCountingRange(IList<object> groups) : Collection<object>(groups), IList
		{
			public int IndexReads { get; private set; }

			object IList.this[int index]
			{
				get
				{
					IndexReads++;
					return this[index];
				}
				set => this[index] = value;
			}
		}

		[Theory]
		[InlineData(4, true, false, false, 4)]
		[InlineData(4, false, false, false, 4)]
		[InlineData(4, false, true, false, 0)]
		[InlineData(3, false, false, false, 0)]
		[InlineData(4, true, true, false, 0)]
		[InlineData(3, true, false, false, 0)]
		[InlineData(4, true, false, true, 8)]
		[InlineData(4, false, false, true, 8)]
		[InlineData(3, true, false, true, 0)]
		[InlineData(4, true, true, true, 0)]
		public async Task LegacyIndexlessOverlappingRefreshUsesAnInBoundsRange(int groupCount, bool legacy, bool strict, bool groupHeader, int changedRows)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string legacySwitch = "Microsoft.Maui.Controls.Android.UseLegacyIndexlessGroupRefresh";
				const string strictSwitch = "Microsoft.Maui.Controls.Android.UseStrictIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(legacySwitch, out var previousLegacy);
				System.AppContext.TryGetSwitch(strictSwitch, out var previousStrict);
				var group = new List<string> { "Repeated" };
				var groups = new IndexlessGroupCollection();
				for (int n = 0; n < groupCount; n++)
					groups.Add(group);

				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = groupHeader ? new DataTemplate(() => new Label()) : null,
				});
				using var observer = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					System.AppContext.SetSwitch(legacySwitch, legacy);
					System.AppContext.SetSwitch(strictSwitch, strict);
					groups.RefreshRangeWithoutIndex(new object[] { group, group });

					if (changedRows > 0)
						Assert.Equal((0, changedRows), Assert.Single(observer.Changes));
					else
						Assert.Empty(observer.Changes);
					Assert.Equal(changedRows > 0 ? 0 : 1, observer.ResetCount);
					Assert.Equal(groupCount * (groupHeader ? 2 : 1), adapter.ItemCount);
				}
				finally
				{
					System.AppContext.SetSwitch(legacySwitch, previousLegacy);
					System.AppContext.SetSwitch(strictSwitch, previousStrict);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, 4, true)]
		[InlineData(true, 0, true)]
		[InlineData(false, 4, false)]
		public async Task IndexlessDuplicateGroupRefreshRetainsHistoricalRangeUnlessStrict(bool strict, int rows, bool decorated)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string switchName = "Microsoft.Maui.Controls.Android.UseStrictIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(switchName, out var previousValue);
				var group = new List<string> { "Repeated" };
				if (!decorated)
					group.Add("Other");
				var groups = new IndexlessGroupCollection { group, group };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = decorated ? new DataTemplate(() => new Label()) : null,
				}, notifier);
				try
				{
					System.AppContext.SetSwitch(switchName, strict);
					group[0] = "New";
					groups.RefreshWithoutIndex(group);
					Assert.Equal(strict ? ("Reset", -1, 0) : ("Change", 0, rows), Assert.Single(notifier.Changes));
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previousValue);
				}
			});
		}

		[Theory]
		[InlineData(0, 4, false)]
		[InlineData(1, 2, false)]
		[InlineData(0, 4, true)]
		[InlineData(1, 2, true)]
		public async Task UniqueIndexlessGroupRefreshRetainsHistoricalRangeWhenInBounds(int index, int changedRows, bool strict)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string switchName = "Microsoft.Maui.Controls.Android.UseStrictIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(switchName, out var previousStrict);
				var groups = new IndexlessGroupCollection { new List<string> { "A", "B" }, new List<string> { "C", "D" } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					System.AppContext.SetSwitch(switchName, strict);
					groups.RefreshWithoutIndex(groups[index]);

					Assert.Equal((index * 2, changedRows), Assert.Single(observer.Changes));
					Assert.Equal(0, observer.ResetCount);
					Assert.Equal(4, adapter.ItemCount);
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previousStrict);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false, 4, 4)]
		[InlineData(true, false, false, 4, 4)]
		[InlineData(false, false, true, 4, 4)]
		[InlineData(true, false, true, 4, 4)]
		[InlineData(false, true, false, 4, 2)]
		[InlineData(true, true, true, 4, 2)]
		[InlineData(false, false, false, 3, 2)]
		public async Task UniqueIndexlessMultiGroupRefreshPreservesInBoundsRangeUnlessStrict(
			bool legacy, bool strict, bool aliasSuffix, int groupCount, int rows)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string legacySwitch = "Microsoft.Maui.Controls.Android.UseLegacyIndexlessGroupRefresh";
				const string strictSwitch = "Microsoft.Maui.Controls.Android.UseStrictIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(legacySwitch, out var previousLegacy);
				System.AppContext.TryGetSwitch(strictSwitch, out var previousStrict);
				var first = new List<string> { "Old" };
				var second = new List<string> { "Second" };
				var last = aliasSuffix ? first : new List<string> { "Fourth" };
				var groups = new IndexlessGroupCollection { first, second };
				if (groupCount > 3)
					groups.Add(new List<string> { "Third" });
				groups.Add(last);
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					System.AppContext.SetSwitch(legacySwitch, legacy);
					System.AppContext.SetSwitch(strictSwitch, strict);
					first[0] = "New";
					groups.RefreshRangeWithoutIndex(new object[] { first, second });
					Assert.Equal((0, rows), Assert.Single(observer.Changes));
					Assert.Equal(0, observer.ResetCount);
					Assert.Equal(groupCount, adapter.ItemCount);
				}
				finally
				{
					System.AppContext.SetSwitch(legacySwitch, previousLegacy);
					System.AppContext.SetSwitch(strictSwitch, previousStrict);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(0, 4)]
		[InlineData(1, 2)]
		public async Task IndexedEqualSizeReplacementRetainsHistoricalRangeWhenInBounds(int index, int changedRows)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var groups = new ObservableCollection<List<string>> { new() { "A", "B" }, new() { "C", "D" } };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);

				groups[index] = ["New", "Other"];

				Assert.Equal(("Change", index * 2, changedRows), Assert.Single(notifier.Changes));
				Assert.Equal("New", source.GetItem(index * 2));
			});
		}

		[Theory]
		[InlineData(false, false, false, false, 0)]
		[InlineData(false, true, false, false, 0)]
		[InlineData(true, false, false, false, 0)]
		[InlineData(true, true, false, false, 0)]
		[InlineData(true, false, true, false, 0)]
		[InlineData(true, false, false, true, 0)]
		[InlineData(false, false, false, false, 1)]
		[InlineData(true, false, false, false, 1)]
		[InlineData(true, false, true, false, 1)]
		public async Task IndexlessReplacementRetainsHistoricalRangeForEqualSizeAliases(
			bool legacy, bool replacementAlreadyPresent, bool strict, bool aliasGrew, int replacedIndex)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string legacySwitch = "Microsoft.Maui.Controls.Android.UseLegacyIndexlessGroupRefresh";
				const string strictSwitch = "Microsoft.Maui.Controls.Android.UseStrictIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(legacySwitch, out var previousLegacy);
				System.AppContext.TryGetSwitch(strictSwitch, out var previousStrict);
				var oldGroup = new List<string> { "Old", "Other" };
				var replacement = new List<string>(oldGroup);
				var groups = replacementAlreadyPresent
					? new IndexlessGroupCollection { oldGroup, replacement, oldGroup }
					: new IndexlessGroupCollection { oldGroup, oldGroup };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					System.AppContext.SetSwitch(legacySwitch, legacy);
					System.AppContext.SetSwitch(strictSwitch, strict);
					if (!replacementAlreadyPresent)
						oldGroup[0] = "New";
					if (aliasGrew)
						oldGroup.Add("Unreported");

					groups.ReplaceWithoutIndex(replacedIndex, replacement);

					if (strict || aliasGrew)
					{
						Assert.Empty(observer.Changes);
						Assert.Equal(1, observer.ResetCount);
					}
					else
					{
						Assert.Equal((0, 4), Assert.Single(observer.Changes));
						Assert.Equal(0, observer.ResetCount);
					}
					Assert.Equal(groups.Count * 2 + (aliasGrew ? 1 : 0), adapter.ItemCount);
				}
				finally
				{
					System.AppContext.SetSwitch(legacySwitch, previousLegacy);
					System.AppContext.SetSwitch(strictSwitch, previousStrict);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, false, "Shared", 1, false, false, false)]
		[InlineData(true, false, "Shared", 1, false, false, false)]
		[InlineData(true, false, "Different", 2, false, false, false)]
		[InlineData(true, true, "Shared", 0, false, false, false)]
		[InlineData(false, false, "Shared", 1, true, false, false)]
		[InlineData(true, false, "Shared", 1, true, false, false)]
		[InlineData(true, false, "Different", 3, true, false, false)]
		[InlineData(true, true, "Shared", 0, true, false, false)]
		[InlineData(true, false, "Shared", 3, true, true, false)]
		[InlineData(true, false, "Shared", 3, true, false, true)]
		public async Task IndexlessReplacementOfLaterSingleRowAliasHonorsCompatibilitySwitch(
			bool legacy, bool strict, string replacementText, int changedRows, bool nonadjacent, bool changeSnapshot,
			bool hasItemTemplate)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string legacySwitch = "Microsoft.Maui.Controls.Android.UseLegacyIndexlessGroupRefresh";
				const string strictSwitch = "Microsoft.Maui.Controls.Android.UseStrictIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(legacySwitch, out var previousLegacy);
				System.AppContext.TryGetSwitch(strictSwitch, out var previousStrict);
				var shared = new List<string> { "Shared" };
				var snapshot = new Queue<string>(new[] { "Between" });
				var groups = new IndexlessGroupCollection { shared };
				if (nonadjacent)
					groups.Add(changeSnapshot ? snapshot : new List<string> { "Between" });
				groups.Add(shared);
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemTemplate = hasItemTemplate ? new DataTemplate(static () => new Label()) : null,
				});
				using var observer = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					System.AppContext.SetSwitch(legacySwitch, legacy);
					System.AppContext.SetSwitch(strictSwitch, strict);
					if (changeSnapshot)
					{
						snapshot.Dequeue();
						snapshot.Enqueue("Updated");
					}
					groups.ReplaceWithoutIndex(groups.Count - 1, new List<string> { new string(replacementText.ToCharArray()) });

					if (changedRows == 0)
						Assert.Empty(observer.Changes);
					else
						Assert.Equal((0, changedRows), Assert.Single(observer.Changes));
					Assert.Equal(strict ? 1 : 0, observer.ResetCount);
					Assert.Equal(groups.Count, adapter.ItemCount);
				}
				finally
				{
					System.AppContext.SetSwitch(legacySwitch, previousLegacy);
					System.AppContext.SetSwitch(strictSwitch, previousStrict);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		sealed class EqualSingleRowGroup(string row) : List<string>([row])
		{
			public override bool Equals(object obj) => obj is EqualSingleRowGroup;
			public override int GetHashCode() => typeof(EqualSingleRowGroup).GetHashCode();
		}

		sealed class EqualTwoRowGroup(object first, object second) : List<object>([first, second])
		{
			public override bool Equals(object obj) => obj is EqualTwoRowGroup;
			public override int GetHashCode() => typeof(EqualTwoRowGroup).GetHashCode();
		}

		sealed class EqualIntGroup() : List<int>([1, 2])
		{
			public override bool Equals(object obj) => obj is EqualIntGroup;
			public override int GetHashCode() => typeof(EqualIntGroup).GetHashCode();
		}

		[Theory]
		[InlineData(false, 0, 4)]
		[InlineData(true, 0, 4)]
		public async Task IndexlessReplacementOfDistinctEqualGroupsKeepsLegacyRangeForUnchangedValueText(
			bool templated, int start, int count)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var groups = new IndexlessGroupCollection { new EqualIntGroup(), new EqualIntGroup() };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemTemplate = templated ? new DataTemplate(static () => new Label()) : null
				}, notifier);

				groups.ReplaceWithoutIndex(1, new EqualIntGroup());

				Assert.Equal(("Change", start, count), Assert.Single(notifier.Changes));
				Assert.Equal(2, source.GetItem(3));
			});
		}

		[Theory]
		[InlineData(false, 0, 4)]
		[InlineData(true, 2, 2)]
		public async Task IndexlessReplacementOfDistinctEqualGroupsKeepsLegacyRangeForUnchangedRows(
			bool distinctBinding, int position, int count)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var first = "First";
				var second = "Second";
				var replacement = distinctBinding ? new string(second.ToCharArray()) : second;
				var groups = new IndexlessGroupCollection
				{
					new EqualTwoRowGroup(first, second),
					new EqualTwoRowGroup(first, second)
				};
				var view = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemTemplate = new DataTemplate(() => new Label())
				};
				using var adapter = new StableIdGroupedAdapter(view);
				using var observer = new ChangeObserver();
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					groups.ReplaceWithoutIndex(1, new EqualTwoRowGroup(first, replacement));
					Assert.Equal((position, count), Assert.Single(observer.Changes));
					Assert.Equal(0, observer.ResetCount);
					Assert.Same(replacement, ((IItemsViewAdapter)adapter).ItemsSource.GetItem(3));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, 0, 4)]
		[InlineData(true, 4, 2)]
		public async Task IndexlessReplacementOfDistinctEqualGroupsWithHeadersOnlyUsesLegacyRangeWhenItCoversReplacement(
			bool interveningGroup, int position, int count)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var groups = new IndexlessGroupCollection { new EqualSingleRowGroup("Shared") };
				if (interveningGroup)
					groups.Add(new List<string> { "Intervening" });
				groups.Add(new EqualSingleRowGroup("Shared"));
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = new DataTemplate(static () => new Label()),
				}, notifier);
				var replacement = new EqualSingleRowGroup("Shared");

				groups.ReplaceWithoutIndex(groups.Count - 1, replacement);

				Assert.Equal(("Change", position, count), Assert.Single(notifier.Changes));
				Assert.Same(replacement, source.GetItem(source.Count - 2));
				Assert.Same("Shared", source.GetItem(source.Count - 1));
			});
		}

		[Theory]
		[InlineData(false, false, null, false, 0)]
		[InlineData(true, false, null, false, 0)]
		[InlineData(true, false, "Replacement", false, 1)]
		[InlineData(true, true, null, false, -1)]
		[InlineData(false, false, null, true, 0)]
		[InlineData(true, false, null, true, 0)]
		[InlineData(true, false, "Replacement", true, 1)]
		[InlineData(true, true, null, true, -1)]
		[InlineData(false, false, "Shared", false, 0)]
		[InlineData(true, false, "Shared", false, 0)]
		[InlineData(true, false, "Shared", true, 1)]
		public async Task IndexlessReplacementOfDistinctEqualGroupsKeepsLegacyCallbackOnlyForAnUnchangedRow(
			bool legacy, bool strict, string replacementText, bool templated, int changedPosition)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string legacySwitch = "Microsoft.Maui.Controls.Android.UseLegacyIndexlessGroupRefresh";
				const string strictSwitch = "Microsoft.Maui.Controls.Android.UseStrictIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(legacySwitch, out var previousLegacy);
				System.AppContext.TryGetSwitch(strictSwitch, out var previousStrict);
				var row = "Shared";
				var replacementRow = replacementText is null ? row : new string(replacementText.ToCharArray());
				if (replacementText is not null)
					Assert.NotSame(row, replacementRow);
				var groups = new IndexlessGroupCollection { new EqualSingleRowGroup(row), new EqualSingleRowGroup(row) };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				if (templated)
					collectionView.ItemTemplate = new DataTemplate(() => new Label());
				using var adapter = new StableIdGroupedAdapter(collectionView);
				var source = (IGroupableItemsViewSource)((IItemsViewAdapter)adapter).ItemsSource;
				var firstGroupSource = source.GetGroupItemsViewSource(0);
				using var observer = new ChangeObserver();
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					System.AppContext.SetSwitch(legacySwitch, legacy);
					System.AppContext.SetSwitch(strictSwitch, strict);
					groups.ReplaceWithoutIndex(1, new EqualSingleRowGroup(replacementRow));

					if (changedPosition == -1)
						Assert.Empty(observer.Changes);
					else
						Assert.Equal((changedPosition, 1), Assert.Single(observer.Changes));
					Assert.Equal(strict ? 1 : 0, observer.ResetCount);
					Assert.Equal(2, adapter.ItemCount);
					if (!strict)
						Assert.Same(firstGroupSource, source.GetGroupItemsViewSource(0));
					Assert.Same(row, source.GetItem(0));
					Assert.Same(replacementRow, source.GetItem(1));
				}
				finally
				{
					System.AppContext.SetSwitch(legacySwitch, previousLegacy);
					System.AppContext.SetSwitch(strictSwitch, previousStrict);
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(true, false, false, false, false, false, 1, 0)]
		[InlineData(false, false, false, false, false, false, 2, 0)]
		[InlineData(true, true, false, false, false, false, 0, 1)]
		[InlineData(true, false, true, false, false, false, 1, 0)]
		[InlineData(false, false, true, false, false, false, 2, 0)]
		[InlineData(true, false, false, true, false, false, 1, 0)]
		[InlineData(false, false, false, true, false, false, 2, 0)]
		[InlineData(true, false, false, true, true, false, 2, 0)]
		[InlineData(true, false, true, true, false, false, 1, 0)]
		[InlineData(true, false, false, false, false, true, 6, 0)]
		[InlineData(true, true, false, false, false, true, 0, 1)]
		[InlineData(true, false, false, true, false, true, 6, 0)]
		public async Task IndexlessReplacementOfSingleRowAliasPreservesSharedIdentity(
			bool shareRow, bool strict, bool templated, bool snapshot, bool priorSnapshotsDiffer, bool decorated, int changedRows, int resetCount)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string legacySwitch = "Microsoft.Maui.Controls.Android.UseLegacyIndexlessGroupRefresh";
				const string strictSwitch = "Microsoft.Maui.Controls.Android.UseStrictIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(legacySwitch, out var previousLegacy);
				System.AppContext.TryGetSwitch(strictSwitch, out var previousStrict);
				var row = new AliasRow("Shared");
				var previousSecondRow = priorSnapshotsDiffer ? new AliasRow("Previously published") : row;
				var enumerations = 0;
				IEnumerable<AliasRow> ChangingSnapshot()
				{
					yield return ++enumerations == 2 ? previousSecondRow : row;
				}
				IEnumerable<AliasRow> shared = !snapshot ? new List<AliasRow> { row }
					: priorSnapshotsDiffer ? ChangingSnapshot() : new Queue<AliasRow>(new[] { row });
				var groups = new IndexlessGroupCollection { shared, shared };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemTemplate = templated ? new DataTemplate(() => new Label()) : null,
					GroupHeaderTemplate = decorated ? new DataTemplate(() => new Label()) : null,
					GroupFooterTemplate = decorated ? new DataTemplate(() => new Label()) : null,
				});
				using var observer = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					System.AppContext.SetSwitch(legacySwitch, !decorated);
					System.AppContext.SetSwitch(strictSwitch, strict);
					var firstItemIndex = decorated ? 1 : 0;
					var secondItemIndex = decorated ? 4 : 1;
					Assert.Same(previousSecondRow, adapter.ItemsSource.GetItem(secondItemIndex));
					var replacement = shareRow ? row : new AliasRow("Shared");
					groups.ReplaceWithoutIndex(1, snapshot
						? new Queue<AliasRow>(new[] { replacement }) : new List<AliasRow> { replacement });

					if (changedRows == 0)
						Assert.Empty(observer.Changes);
					else
						Assert.Equal((0, changedRows), Assert.Single(observer.Changes));
					Assert.Equal(resetCount, observer.ResetCount);
					Assert.Equal(decorated ? 6 : 2, adapter.ItemCount);
					Assert.Same(row, adapter.ItemsSource.GetItem(firstItemIndex));
					Assert.Same(replacement, adapter.ItemsSource.GetItem(secondItemIndex));
				}
				finally
				{
					System.AppContext.SetSwitch(legacySwitch, previousLegacy);
					System.AppContext.SetSwitch(strictSwitch, previousStrict);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(1, false, null, false, true, false, 1)]
		[InlineData(2, false, null, false, true, false, 2)]
		[InlineData(1, true, null, false, true, false, 1)]
		[InlineData(1, true, null, false, false, false, 1)]
		[InlineData(2, true, null, false, true, false, 2)]
		[InlineData(1, true, 1, false, true, false, 1)]
		[InlineData(1, true, 2, false, true, false, 2)]
		[InlineData(1, false, 2, false, true, false, 2)]
		[InlineData(1, false, null, true, true, false, 1)]
		[InlineData(2, false, null, true, true, false, 2)]
		[InlineData(1, true, null, true, true, false, 1)]
		[InlineData(1, false, 2, true, true, false, 2)]
		[InlineData(1, false, null, true, false, false, 1)]
		[InlineData(1, false, null, true, true, true, 0)]
		public async Task LegacyIndexlessReplacementOfValueTypeAliasRequiresAnUnchangedRow(
			int replacement, bool templated, int? decimalScale, bool snapshot, bool legacy, bool strict, int changedRows)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string legacySwitch = "Microsoft.Maui.Controls.Android.UseLegacyIndexlessGroupRefresh";
				const string strictSwitch = "Microsoft.Maui.Controls.Android.UseStrictIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(legacySwitch, out var previousLegacy);
				System.AppContext.TryGetSwitch(strictSwitch, out var previousStrict);
				IEnumerable shared = decimalScale.HasValue ? CreateGroup(1.0m, snapshot) : CreateGroup(1, snapshot);
				IEnumerable replacementGroup = decimalScale.HasValue
					? CreateGroup(decimalScale == 1 ? 1.0m : 1.00m, snapshot)
					: CreateGroup(replacement, snapshot);
				var groups = new IndexlessGroupCollection { shared, shared };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemTemplate = templated ? new DataTemplate(static () => new Label()) : null,
				});
				using var observer = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					System.AppContext.SetSwitch(legacySwitch, legacy);
					System.AppContext.SetSwitch(strictSwitch, strict);
					groups.ReplaceWithoutIndex(1, replacementGroup);
					if (strict)
						Assert.Empty(observer.Changes);
					else
						Assert.Equal((0, changedRows), Assert.Single(observer.Changes));
					Assert.Equal(strict ? 1 : 0, observer.ResetCount);
					Assert.Equal(2, adapter.ItemCount);
				}
				finally
				{
					System.AppContext.SetSwitch(legacySwitch, previousLegacy);
					System.AppContext.SetSwitch(strictSwitch, previousStrict);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});

			static IEnumerable CreateGroup<T>(T row, bool snapshot) =>
				snapshot ? new Queue<T>([row]) : new List<T> { row };
		}

		sealed class AliasRow(string text)
		{
			public override string ToString() => text;
		}

		[Fact]
		public async Task IndexlessReplacementOfTemplatedTimeSpanAliasPreservesSingleRowCallback()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var value = System.TimeSpan.FromMinutes(1);
				var shared = new List<System.TimeSpan> { value };
				var groups = new IndexlessGroupCollection { shared, shared };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView
				{
					IsGrouped = true,
					ItemTemplate = new DataTemplate(static () =>
					{
						var label = new Label();
						label.SetBinding(Label.TextProperty, ".");
						return label;
					}),
					ItemsSource = groups,
				});
				using var observer = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					groups.ReplaceWithoutIndex(1, new List<System.TimeSpan> { value });
					Assert.Equal((0, 1), Assert.Single(observer.Changes));
					Assert.Equal(0, observer.ResetCount);
					Assert.Equal(2, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(0, 1)]
		[InlineData(2, 2)]
		public async Task IndexlessReplacementOfTemplatedDateTimeOffsetAliasPreservesRangeForIdenticalRepresentation(
			int replacementOffsetHours, int changedRows)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var value = new System.DateTimeOffset(2026, 12, 16, 0, 0, 0, System.TimeSpan.Zero);
				var shared = new List<System.DateTimeOffset> { value };
				var groups = new IndexlessGroupCollection { shared, shared };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView
				{
					IsGrouped = true,
					ItemTemplate = new DataTemplate(static () =>
					{
						var label = new Label();
						label.SetBinding(Label.TextProperty, ".");
						return label;
					}),
					ItemsSource = groups,
				});
				using var observer = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					groups.ReplaceWithoutIndex(1, new List<System.DateTimeOffset>
					{
						value.ToOffset(System.TimeSpan.FromHours(replacementOffsetHours)),
					});
					Assert.Equal((0, changedRows), Assert.Single(observer.Changes));
					Assert.Equal(0, observer.ResetCount);
					Assert.Equal(2, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(System.DateTimeKind.Utc, 1)]
		[InlineData(System.DateTimeKind.Unspecified, 2)]
		public async Task IndexlessReplacementOfTemplatedDateTimeAliasPreservesRangeForIdenticalRepresentation(
			System.DateTimeKind replacementKind, int changedRows)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var date = new System.DateTime(2026, 12, 16, 0, 0, 0, System.DateTimeKind.Utc);
				var shared = new List<System.DateTime> { date };
				var groups = new IndexlessGroupCollection { shared, shared };
				using var adapter = new StableIdGroupedAdapter(new CollectionView
				{
					IsGrouped = true,
					ItemTemplate = new DataTemplate(static () => new Label()),
					ItemsSource = groups,
				});
				using var observer = new ChangeObserver();
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					groups.ReplaceWithoutIndex(1, new List<System.DateTime> { System.DateTime.SpecifyKind(date, replacementKind) });
					Assert.Equal((0, changedRows), Assert.Single(observer.Changes));
					Assert.Equal(0, observer.ResetCount);
					Assert.Equal(2, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, true, false)]
		[InlineData(false, true, true)]
		public async Task IndexlessReplacementOfSeparatedSnapshotAliasesPreservesOnlyUnchangedRows(bool legacy, bool iterator, bool changed)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string switchName = "Microsoft.Maui.Controls.Android.UseLegacyIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(switchName, out var previous);
				var first = CreateGroup("A");
				var second = CreateGroup("B");
				var groups = new IndexlessGroupCollection { first, second, new[] { "M" }, new[] { "N" }, first, second };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);
				try
				{
					System.AppContext.SetSwitch(switchName, legacy);
					groups.ReplaceRangeWithoutIndex(4, new object[] { first, second },
						new object[] { CreateGroup("A"), CreateGroup(changed ? "New" : "B") });

					Assert.Equal(changed ? ("Reset", -1, 0) : ("Change", 0, 4), Assert.Single(notifier.Changes));
					Assert.Equal(6, source.Count);
					Assert.Equal("A", source.GetItem(4));
					Assert.Equal(changed ? "New" : "B", source.GetItem(5));
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previous);
				}

				IEnumerable<string> CreateGroup(string row) => iterator ? YieldRow(row) : new Queue<string>([row]);

				static IEnumerable<string> YieldRow(string row)
				{
					yield return row;
				}
			});
		}

		[Fact]
		public async Task LegacyIndexlessReplacementFindsDifferentReferencesInRepeatedRange()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string switchName = "Microsoft.Maui.Controls.Android.UseLegacyIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(switchName, out var previousValue);
				var repeated = new List<string> { "Same" };
				var marker = new List<string> { "Marker" };
				var replacement = new List<string> { "New" };
				var groups = new IndexlessGroupCollection { repeated, repeated, repeated, marker, repeated };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);
				try
				{
					System.AppContext.SetSwitch(switchName, true);
					groups.ReplaceRangeWithoutIndex(1, new object[] { repeated, repeated, marker },
						new object[] { replacement, repeated, marker });

					Assert.Equal(("Change", 0, 4), Assert.Single(notifier.Changes));
					Assert.Equal("New", source.GetItem(1));
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previousValue);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false, false, "Change", 4, false)]
		[InlineData(false, false, true, false, "Reset", 0, false)]
		[InlineData(false, true, false, false, "Reset", 0, false)]
		[InlineData(true, false, false, false, "Change", 4, false)]
		[InlineData(true, false, true, false, "Change", 6, false)]
		[InlineData(true, true, false, false, "Reset", 0, false)]
		[InlineData(true, false, false, true, "Change", 12, false)]
		[InlineData(true, false, true, false, "Change", 6, true)]
		public async Task LegacyIndexlessReplacementKeepsTheCallbackOnlyForUnchangedSeparatedAliases(
			bool legacy, bool strict, bool changedRow, bool hasGroupHeader, string action, int changeCount, bool hasItemTemplate)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string legacySwitch = "Microsoft.Maui.Controls.Android.UseLegacyIndexlessGroupRefresh";
				const string strictSwitch = "Microsoft.Maui.Controls.Android.UseStrictIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(legacySwitch, out var previousLegacy);
				System.AppContext.TryGetSwitch(strictSwitch, out var previousStrict);
				var first = new List<object> { new object() };
				var second = new List<object> { new object() };
				var replacement = changedRow ? new object() : second[0];
				var groups = new IndexlessGroupCollection { first, second, new List<string> { "M" }, new List<string> { "N" }, first, second };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = hasGroupHeader ? new DataTemplate(() => new Label()) : null,
					ItemTemplate = hasItemTemplate ? new DataTemplate(() => new Label()) : null,
				}, notifier);
				try
				{
					System.AppContext.SetSwitch(legacySwitch, legacy);
					System.AppContext.SetSwitch(strictSwitch, strict);
					var newFirst = new List<object>(first);
					var newSecond = new List<object> { replacement };
					groups.ReplaceRangeWithoutIndex(4, new object[] { first, second },
						new object[] { newFirst, newSecond });

					Assert.Equal((action, changeCount == 0 ? -1 : 0, changeCount), Assert.Single(notifier.Changes));
					if (hasGroupHeader)
					{
						Assert.Equal(12, source.Count);
						Assert.Same(newFirst, source.GetItem(8));
						Assert.Same(first[0], source.GetItem(9));
						Assert.Same(newSecond, source.GetItem(10));
						Assert.Same(replacement, source.GetItem(11));
					}
					else
					{
						Assert.Equal(6, source.Count);
						Assert.Same(first[0], source.GetItem(4));
						Assert.Same(replacement, source.GetItem(5));
					}
				}
				finally
				{
					System.AppContext.SetSwitch(legacySwitch, previousLegacy);
					System.AppContext.SetSwitch(strictSwitch, previousStrict);
				}
			});
		}

		[Fact]
		public async Task IndexlessReplacementOfSeparatedAliasesKeepsUnchangedBoxedValues()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<int> { 1 };
				var second = new List<int> { 2 };
				var groups = new IndexlessGroupCollection { first, second, new List<int> { 3 }, new List<int> { 4 }, first, second };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);

				groups.ReplaceRangeWithoutIndex(4, new object[] { first, second }, new object[] { new List<int> { 1 }, new List<int> { 2 } });

				Assert.Equal(("Change", 0, 4), Assert.Single(notifier.Changes));
				Assert.Equal(1, source.GetItem(4));
				Assert.Equal(2, source.GetItem(5));
			});
		}

		[Fact]
		public async Task LegacyIndexlessReplacementKeepsTheCallbackForTemplatedSeparatedAliases()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string legacySwitch = "Microsoft.Maui.Controls.Android.UseLegacyIndexlessGroupRefresh";
				const string strictSwitch = "Microsoft.Maui.Controls.Android.UseStrictIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(legacySwitch, out var previousLegacy);
				System.AppContext.TryGetSwitch(strictSwitch, out var previousStrict);
				var first = new List<string> { "A" };
				var second = new List<string> { "B" };
				var middleFirst = new List<string> { "M" };
				var middleSecond = new List<string> { "N" };
				var groups = new IndexlessGroupCollection { first, second, middleFirst, middleSecond, first, second };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemTemplate = new DataTemplate(static () =>
					{
						var label = new Label { HeightRequest = 20 };
						label.SetBinding(Label.TextProperty, ".");
						return label;
					})
				};
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recyclerView = handler.PlatformView;
				var adapter = recyclerView.GetAdapter();
				using var changes = new ChangeObserver();
				LayoutAndGetViewHolder(recyclerView);
				adapter.RegisterAdapterDataObserver(changes);
				try
				{
					System.AppContext.SetSwitch(legacySwitch, true);
					System.AppContext.SetSwitch(strictSwitch, false);
					groups.ReplaceRangeWithoutIndex(4, new object[] { first, second },
						new object[] { new List<string>(first), new List<string>(second) });

					Assert.Equal((0, 4), Assert.Single(changes.Changes));
					Assert.Equal(0, changes.ResetCount);
					Assert.Equal(6, adapter.ItemCount);

					LayoutAndGetViewHolder(recyclerView);
					var expected = new[] { first[0], second[0], middleFirst[0], middleSecond[0], first[0], second[0] };
					for (int n = 0; n < expected.Length; n++)
					{
						var holder = Assert.IsType<TemplatedItemViewHolder>(recyclerView.FindViewHolderForAdapterPosition(n));
						var label = Assert.IsType<Label>(holder.View);
						Assert.Same(expected[n], label.BindingContext);
						Assert.Equal(expected[n], label.Text);
					}
				}
				finally
				{
					System.AppContext.SetSwitch(legacySwitch, previousLegacy);
					System.AppContext.SetSwitch(strictSwitch, previousStrict);
					adapter.UnregisterAdapterDataObserver(changes);
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task RemovingGroupRangeUsesPublishedCountsAndKeepsSurvivorTracked()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var second = new List<string> { "Second", "Third" };
				var survivor = new ObservableCollection<string> { "Survivor" };
				var groups = new IndexlessGroupCollection { new List<string> { "Prefix" }, survivor };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);

				groups.InsertGroups(1, [first, second]);
				Assert.Equal(("Insert", 1, 3), Assert.Single(notifier.Changes));
				Assert.Equal("Survivor", source.GetItem(4));
				notifier.Changes.Clear();

				first.Clear();
				second.Add("Unreported");
				second.Add("Also unreported");
				groups.RemoveGroups(1, 2);
				Assert.Equal(("Remove", 1, 3), Assert.Single(notifier.Changes));
				Assert.Equal(2, source.Count);
				Assert.Equal("Prefix", source.GetItem(0));
				Assert.Equal("Survivor", source.GetItem(1));

				notifier.Changes.Clear();
				survivor.Add("New survivor row");
				Assert.Equal(("Insert", 2, 1), Assert.Single(notifier.Changes));
				Assert.Equal("New survivor row", source.GetItem(2));

				notifier.Changes.Clear();
				groups.RemoveAt(1);
				Assert.Equal(("Remove", 1, 2), Assert.Single(notifier.Changes));
			});
		}

		[Theory]
		[InlineData(true, false, true, 0, 4)]
		[InlineData(true, false, false, 0, 2)]
		[InlineData(false, false, true, 0, 4)]
		[InlineData(false, false, false, 0, 0)]
		[InlineData(true, true, true, 0, 0)]
		[InlineData(true, false, true, 2, 4)]
		[InlineData(false, false, true, 2, 4)]
		public async Task IndexlessReplacementOfDistinctGroupsRetainsInBoundsLegacyAliasRange(
			bool legacy, bool strict, bool equalAliasRange, int replacedIndex, int rangeCount)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string legacySwitch = "Microsoft.Maui.Controls.Android.UseLegacyIndexlessGroupRefresh";
				const string strictSwitch = "Microsoft.Maui.Controls.Android.UseStrictIndexlessGroupRefresh";
				System.AppContext.TryGetSwitch(legacySwitch, out var previousLegacy);
				System.AppContext.TryGetSwitch(strictSwitch, out var previousStrict);
				var first = new List<string> { "A" };
				var second = new List<string> { "B" };
				var groups = new IndexlessGroupCollection
				{
					first, second, first, equalAliasRange ? second : new List<string> { "D0", "D1" }
				};
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);
				try
				{
					System.AppContext.SetSwitch(legacySwitch, legacy);
					System.AppContext.SetSwitch(strictSwitch, strict);
					first[0] = "Updated alias";
					groups.ReplaceRangeWithoutIndex(replacedIndex, new object[] { first, second },
						new object[] { new List<string> { "X" }, new List<string> { "Y" } });

					Assert.Equal(rangeCount == 0 ? ("Reset", -1, 0) : ("Change", 0, rangeCount),
						Assert.Single(notifier.Changes));
					Assert.Equal("Updated alias", source.GetItem(2 - replacedIndex));
				}
				finally
				{
					System.AppContext.SetSwitch(legacySwitch, previousLegacy);
					System.AppContext.SetSwitch(strictSwitch, previousStrict);
				}
			});
		}

		[Fact]
		public async Task DecoratedIndexlessReplacementRetainsRangeCoveringNewHeaders()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A" };
				var second = new List<string> { "B" };
				var replacementFirst = new List<string>(first);
				var replacementSecond = new List<string>(second);
				var groups = new IndexlessGroupCollection { first, second, first, second };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = new DataTemplate(() => new Label()),
				}, notifier);

				groups.ReplaceRangeWithoutIndex(2, new object[] { first, second },
					new object[] { replacementFirst, replacementSecond });

				Assert.Equal(("Change", 0, 8), Assert.Single(notifier.Changes));
				Assert.Same(replacementFirst, source.GetItem(4));
				Assert.Same(replacementSecond, source.GetItem(6));
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task ReentrantOuterChangeDuringInsertionPublishesSnapshotRefresh(bool clear)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var snapshot = new Queue<string>(new[] { "Old" });
				var groups = new ObservableCollection<IEnumerable<string>> { snapshot };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new InsertionObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					observer.AfterInsertion = () =>
					{
						observer.AfterInsertion = null;
						if (clear)
							groups.Clear();
						else
							groups.Add(new List<string> { "Nested" });
					};
					snapshot.Dequeue();
					snapshot.Enqueue("New");
					groups.Add(new List<string> { "Inserted" });

					Assert.Equal((1, 1), Assert.Single(observer.Insertions));
					Assert.Equal(1, observer.ResetCount);
					Assert.Equal(clear ? 0 : 3, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(1, 3, 6)]
		[InlineData(3, 1, 3)]
		public async Task MovingObservableGroupKeepsIncrementalNotifications(int oldIndex, int newIndex, int insertionIndex)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var groups = new ObservableCollection<ObservableCollection<string>>
				{
					new() { "Prefix" },
					new() { "First", "Second" },
					new() { "Middle" },
					new() { "Third", "Fourth" }
				};
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				groups.Move(oldIndex, newIndex);

				Assert.Equal(("Change", 1, 5), Assert.Single(notifier.Changes));
				Assert.Equal(groups.SelectMany(group => group), Enumerable.Range(0, source.Count).Select(index => (string)source.GetItem(index)));
				notifier.Changes.Clear();

				groups[newIndex].Add("Added");
				Assert.Equal(("Insert", insertionIndex, 1), Assert.Single(notifier.Changes));
				Assert.Equal("Added", source.GetItem(insertionIndex));
			});
		}

		[Theory]
		[InlineData(1, 2, 4, 6, false)]
		[InlineData(2, 1, 1, 2, false)]
		[InlineData(1, 2, 4, 6, true)]
		public async Task MovingAnObservableGroupRangeKeepsItsRowsAndChildCallbackOrder(
			int from, int to, int replacementIndex, int insertionIndex, bool resizeSnapshot)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var snapshot = new Queue<string>(["Suffix"]);
				var groups = new IndexlessGroupCollection
				{
					new ObservableCollection<string> { "Prefix" },
					new ObservableCollection<string> { "First", "Second" },
					new ObservableCollection<string> { "Middle" },
					new ObservableCollection<string> { "Third", "Fourth", "Fifth" },
					snapshot,
				};
				var moved = (ObservableCollection<string>)groups[from];
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var changes = new ChangeObserver();
				using var insertions = new InsertionObserver();
				var source = Assert.IsType<ObservableGroupedSource>(adapter.ItemsSource);
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(changes);
				adapter.RegisterAdapterDataObserver(insertions);
				try
				{
					var observedReplacement = false;
					moved.CollectionChanged += (_, args) =>
					{
						if (args.Action == NotifyCollectionChangedAction.Replace)
						{
							Assert.Empty(changes.Changes);
							observedReplacement = true;
						}
					};

					if (resizeSnapshot)
						snapshot.Enqueue("Snapshot grew");
					groups.MoveGroups(from, to, 2);

					Assert.Equal(resizeSnapshot ? 1 : 0, changes.ResetCount);
					if (resizeSnapshot)
						Assert.Empty(changes.Changes);
					else
						Assert.Equal((1, 6), Assert.Single(changes.Changes));
					Assert.Equal(groups.Cast<IEnumerable<string>>().SelectMany(static group => group),
						Enumerable.Range(0, source.Count).Select(index => (string)source.GetItem(index)));
					changes.Changes.Clear();

					moved[0] = "Replaced";
					Assert.True(observedReplacement);
					Assert.Equal((replacementIndex, 1), Assert.Single(changes.Changes));
					Assert.Equal("Replaced", source.GetItem(replacementIndex));
					moved.Add("Added");
					Assert.Equal((insertionIndex, 1), Assert.Single(insertions.Insertions));
					Assert.Equal("Added", source.GetItem(insertionIndex));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(insertions);
					adapter.UnregisterAdapterDataObserver(changes);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(0, 1, false)]
		[InlineData(2, 0, true)]
		public async Task AddingAnOuterGroupKeepsApplicationListenersBeforeChildAdapterCallbacks(
			int groupIndex, int childPosition, bool replaceDuringInsertion)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var child = new ObservableCollection<string> { "First" };
				var groups = new ObservableCollection<ObservableCollection<string>> { child, new() { "Second" } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var changes = new ChangeObserver();
				using var insertions = new InsertionObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(changes);
				adapter.RegisterAdapterDataObserver(insertions);
				try
				{
					var source = Assert.IsType<ObservableGroupedSource>(adapter.ItemsSource);
					var childSource = source.GetGroupItemsViewSource(0);
					Assert.Equal(2, adapter.ItemCount);
					var observed = false;
					child.CollectionChanged += (_, _) =>
					{
						Assert.Empty(changes.Changes);
						observed = true;
					};

					if (replaceDuringInsertion)
						insertions.AfterInsertion = () => child[0] = "Replaced";

					groups.Insert(groupIndex, new ObservableCollection<string> { "Added" });
					Assert.Equal((groupIndex, 1), Assert.Single(insertions.Insertions));
					Assert.Equal(0, changes.ResetCount);
					if (!replaceDuringInsertion)
						child[0] = "Replaced";

					Assert.True(observed);
					Assert.Equal(3, adapter.ItemCount);
					Assert.Equal((childPosition, 1), Assert.Single(changes.Changes));
					Assert.Same(childSource, source.GetGroupItemsViewSource(childPosition));
					Assert.Equal("Replaced", source.GetItem(childPosition));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(insertions);
					adapter.UnregisterAdapterDataObserver(changes);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData("First")]
		[InlineData("Replacement")]
		public async Task AddingAnOuterGroupFromAChildReplacementDoesNotPublishTheInFlightReplacement(string replacement)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var child = new ObservableCollection<string> { "First" };
				var groups = new ObservableCollection<ObservableCollection<string>> { child };
				child.CollectionChanged += (_, args) =>
				{
					if (args.Action == NotifyCollectionChangedAction.Replace && groups.Count == 1)
						groups.Add(new ObservableCollection<string> { "Added" });
				};

				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var changes = new ChangeObserver();
				using var insertions = new InsertionObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(changes);
				adapter.RegisterAdapterDataObserver(insertions);
				try
				{
					child[0] = replacement;

					Assert.Equal((1, 1), Assert.Single(insertions.Insertions));
					Assert.Empty(changes.Changes);
					Assert.Equal(0, changes.ResetCount);
					Assert.Equal(2, adapter.ItemCount);
					Assert.Equal(replacement, adapter.ItemsSource.GetItem(0));
					Assert.Equal("Added", adapter.ItemsSource.GetItem(1));

					child[0] = "Later";

					Assert.Equal((0, 1), Assert.Single(changes.Changes));
					Assert.Equal("Later", adapter.ItemsSource.GetItem(0));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(insertions);
					adapter.UnregisterAdapterDataObserver(changes);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task AddingAnOuterGroupFromAChildInsertionPublishesBothInsertions()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var child = new ObservableCollection<string> { "First" };
				var groups = new ObservableCollection<ObservableCollection<string>> { child };
				child.CollectionChanged += (_, args) =>
				{
					if (args.Action == NotifyCollectionChangedAction.Add && groups.Count == 1)
						groups.Add(new ObservableCollection<string> { "Group row" });
				};

				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var insertions = new InsertionObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(insertions);
				try
				{
					child.Add("Child row");

					Assert.Equal(new[] { (1, 1), (1, 1) }, insertions.Insertions);
					Assert.Equal(3, adapter.ItemCount);
					Assert.Equal("Child row", adapter.ItemsSource.GetItem(1));
					Assert.Equal("Group row", adapter.ItemsSource.GetItem(2));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(insertions);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(0, false)]
		[InlineData(1, true)]
		[InlineData(2, false)]
		public async Task QueuedGroupMoveKeepsLiveOrder(int addedGroups, bool snapshot)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var first = new List<string> { "A" };
				var groups = new ObservableCollection<IEnumerable<string>>
				{
					snapshot ? first.Select(item => item) : first,
					new List<string> { "B" }
				};
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				// Keep the UI queue from draining until all three notifications have been posted.
				var mutations = new Task(() =>
				{
					if (addedGroups > 0)
						groups.Add(new List<string> { "C" });
					if (addedGroups > 1)
						groups.Add(new List<string> { "D" });
					groups.Move(0, 1);
				});
				var worker = new System.Threading.Thread(() => mutations.RunSynchronously()) { IsBackground = true };
				worker.Start();
				Assert.True(worker.Join(System.TimeSpan.FromSeconds(5)));
				await mutations;
				Assert.Empty(notifier.Changes);

				await collectionView.Dispatcher.DispatchAsync(() =>
				{
					Assert.Equal(new[] { "B", "A", "C", "D" }.Take(2 + addedGroups),
						Enumerable.Range(0, source.Count).Select(index => (string)source.GetItem(index)));
					if (addedGroups == 0)
						Assert.Equal(("Change", 0, 2), Assert.Single(notifier.Changes));
				}).WaitAsync(System.TimeSpan.FromSeconds(5));
			});
		}

		[Theory]
		[InlineData(NotifyCollectionChangedAction.Add, true)]
		[InlineData(NotifyCollectionChangedAction.Move, true)]
		[InlineData(NotifyCollectionChangedAction.Remove, false)]
		[InlineData(NotifyCollectionChangedAction.Remove, true)]
		[InlineData(NotifyCollectionChangedAction.Replace, false)]
		[InlineData(NotifyCollectionChangedAction.Replace, true)]
		public async Task UpdatingOuterGroupsKeepsApplicationListenersBeforeChildAdapterCallbacks(
			NotifyCollectionChangedAction action, bool enumerableChild)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var enumerable = new ObservableEnumerableGroup { "Kept" };
				var list = new ObservableCollection<string> { "Kept" };
				IEnumerable<string> child = enumerableChild ? enumerable : list;
				var groups = new ObservableCollection<IEnumerable<string>> { child, new List<string> { "Other" } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var changes = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(changes);
				var callbackCount = 0;
				NotifyCollectionChangedEventHandler applicationHandler = (_, _) =>
				{
					Assert.Empty(changes.Changes);
					callbackCount++;
				};
				var observableChild = (INotifyCollectionChanged)child;
				observableChild.CollectionChanged += applicationHandler;
				try
				{
					switch (action)
					{
						case NotifyCollectionChangedAction.Add:
							groups.Add(new List<string> { "Added" });
							break;
						case NotifyCollectionChangedAction.Move:
							groups.Move(0, 1);
							break;
						case NotifyCollectionChangedAction.Remove:
							groups.RemoveAt(1);
							break;
						case NotifyCollectionChangedAction.Replace:
							groups[1] = new List<string> { "Replacement group" };
							break;
					}

					Assert.Equal(0, changes.ResetCount);
					changes.Changes.Clear();
					if (enumerableChild)
						enumerable.Replace(0, "Replacement row");
					else
						list[0] = "Replacement row";

					Assert.Equal(1, callbackCount);
					var childPosition = action == NotifyCollectionChangedAction.Move ? 1 : 0;
					Assert.Equal((childPosition, 1), Assert.Single(changes.Changes));
					Assert.Equal("Replacement row", adapter.ItemsSource.GetItem(childPosition));
				}
				finally
				{
					observableChild.CollectionChanged -= applicationHandler;
					adapter.UnregisterAdapterDataObserver(changes);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, 1, false)]
		[InlineData(true, 1, false)]
		[InlineData(true, 2, false)]
		[InlineData(true, 1, true)]
		public async Task GroupInsertionKeepsItemsInView(bool indexless, int count, bool repeatGroup)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var groups = new IndexlessGroupCollection { first, repeatGroup ? new List<string> { "Other" } : "ignored" };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView
				};
				var handler = CreateHandler<ScrollRecordingCollectionViewHandler>(collectionView);
				var recyclerView = Assert.IsType<ScrollRecordingRecyclerView>(handler.PlatformView);
				var adapter = recyclerView.GetAdapter();
				using var observer = new InsertionObserver();
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					LayoutAndGetViewHolder(recyclerView);
					recyclerView.Requests.Clear();
					observer.Insertions.Clear();
					observer.ResetCount = 0;

					var added = repeatGroup ? first : new List<string> { "Added" };
					if (indexless)
						groups.InsertWithoutIndex(0, count == 1 ? [added] : [added, new List<string> { "Another" }]);
					else
						groups.Insert(0, added);

					Assert.Equal((0, count), Assert.Single(observer.Insertions));
					Assert.Equal(0, observer.ResetCount);
					var request = Assert.Single(recyclerView.Requests);
					Assert.Equal(0, request.Index);
					Assert.Equal(-1, request.GroupIndex);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					collectionView.Handler = null;
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task QueuedMovesBackToTrackedOrderRefreshSnapshot(bool grow)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var snapshot = new Queue<string>(new[] { "Old" });
				var groups = new ObservableCollection<IEnumerable<string>> { snapshot, new List<string> { "Second" } };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				RunWhileUiQueueIsBlocked(() =>
				{
					if (!grow)
						snapshot.Dequeue();
					snapshot.Enqueue("New");
					groups.Move(0, 1);
					groups.Move(1, 0);
				});
				Assert.Empty(notifier.Changes);

				await collectionView.Dispatcher.DispatchAsync(() =>
				{
					Assert.Equal(grow
						? new[] { ("Reset", -1, 0), ("Change", 0, 3) }
						: new[] { ("Change", 0, 2), ("Change", 0, 2) }, notifier.Changes);
					Assert.Equal(grow ? new[] { "Old", "New", "Second" } : new[] { "New", "Second" },
						Enumerable.Range(0, source.Count).Select(index => (string)source.GetItem(index)));
				}).WaitAsync(System.TimeSpan.FromSeconds(5));
			});
		}

		[Theory]
		[InlineData(false, 2)]
		[InlineData(true, 0)]
		public async Task QueuedMovesBackToTrackedOrderStillNotifyUnchangedRows(bool empty, int changedCount)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var groups = new ObservableCollection<List<string>>
				{
					empty ? new() : new() { "A" },
					empty ? new() : new() { "B" },
					new() { "Trailing" }
				};
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				RunWhileUiQueueIsBlocked(() =>
				{
					groups.Move(0, 1);
					groups.Move(1, 0);
				});
				Assert.Empty(notifier.Changes);

				await collectionView.Dispatcher.DispatchAsync(() =>
				{
					Assert.Equal(new[] { ("Change", 0, changedCount), ("Change", 0, changedCount) }, notifier.Changes);
					Assert.Equal(empty ? new[] { "Trailing" } : new[] { "A", "B", "Trailing" },
						Enumerable.Range(0, source.Count).Select(index => (string)source.GetItem(index)));
				}).WaitAsync(System.TimeSpan.FromSeconds(5));
			});
		}

		[Fact]
		public async Task RemovingGroupBeforeIgnoredTrailingScalarPublishesGranularRemoval()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var groups = new ObservableCollection<object> { new List<string> { "First" }, new List<string> { "Second" }, "ignored" };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				groups.RemoveAt(0);

				Assert.Equal(("Remove", 0, 1), Assert.Single(notifier.Changes));
				Assert.Equal(1, source.Count);
				Assert.Equal("Second", source.GetItem(0));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReplacingOrMovingGroupsBeforeIgnoredTrailingScalarPublishesRangeChange(bool move)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var groups = new ObservableCollection<object> { new List<string> { "First" }, new List<string> { "Second" }, "ignored" };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				if (move)
					groups.Move(0, 1);
				else
					groups[0] = new List<string> { "Replacement" };

				Assert.Equal(("Change", 0, move ? 2 : 1), Assert.Single(notifier.Changes));
				Assert.Equal(2, source.Count);
				Assert.Equal(move ? "Second" : "Replacement", source.GetItem(0));
				Assert.Equal(move ? "First" : "Second", source.GetItem(1));
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task QueuedRemovalReconcilesSurvivingGroups(bool moveGroup)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var first = new List<string> { "First" };
				var survivor = new Queue<string>(new[] { "Survivor" });
				var groups = moveGroup
					? new ObservableCollection<object> { first, survivor, new List<string> { "Removed" } }
					: new ObservableCollection<object> { "ignored", first, new List<string> { "Survivor" } };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				RunWhileUiQueueIsBlocked(() =>
				{
					if (moveGroup)
					{
						first.Clear();
						groups.RemoveAt(2);
						groups.Move(0, 1);
					}
					else
					{
						groups.RemoveAt(1);
						groups.RemoveAt(0);
					}
				});
				Assert.Empty(notifier.Changes);

				await collectionView.Dispatcher.DispatchAsync(() =>
				{
					Assert.Equal(moveGroup
						? new[] { ("Reset", -1, 0), ("Change", 0, 1) }
						: new[] { ("Reset", -1, 0) }, notifier.Changes);
					Assert.Equal(1, source.Count);
					Assert.Equal("Survivor", source.GetItem(0));
				}).WaitAsync(System.TimeSpan.FromSeconds(5));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task OuterGroupResetDiscardsAbsorbedChildInsertion(bool snapshotSizeChanged)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var first = new ObservableEnumerableGroup { "First" };
				var snapshot = new Queue<string>(new[] { "Snapshot" });
				var groups = new ObservableCollection<IEnumerable<string>> { first, snapshot };
				var added = new ObservableEnumerableGroup { "Added" };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				RunWhileUiQueueIsBlocked(() =>
				{
					if (snapshotSizeChanged)
						snapshot.Enqueue("Grew");
					groups.Add(added);
					if (!snapshotSizeChanged)
						groups.Add(new List<string> { "Another" });
					first.Add("Queued");
				});
				Assert.Empty(notifier.Changes);

				await collectionView.Dispatcher.DispatchAsync(() =>
				{
					// When two outer events are queued, only the first needs to absorb the child
					// mutation, but a second outer reset is still allowed.
					Assert.Equal(Enumerable.Repeat(("Reset", -1, 0), snapshotSizeChanged ? 1 : 2), notifier.Changes);
					Assert.Equal("Queued", source.GetItem(1));
					notifier.Changes.Clear();

					first.Add("Later");
					added.Add("Last");
					Assert.Equal(new[] { ("Insert", 2, 1), ("Insert", snapshotSizeChanged ? 6 : 5, 1) }, notifier.Changes);
					notifier.Changes.Clear();

					groups.RemoveAt(0);
					Assert.Equal(("Remove", 0, 3), Assert.Single(notifier.Changes));
				}).WaitAsync(System.TimeSpan.FromSeconds(5));
			});
		}

		[Fact]
		public async Task SnapshotResetDiscardsChildInsertionBeforeTheAdapterListenerRuns()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var child = new ObservableEnumerableGroup { "First" };
				var snapshot = new Queue<string>(["Snapshot"]);
				var groups = new ObservableCollection<IEnumerable<string>> { child, snapshot };
				child.CollectionChanged += (_, _) =>
				{
					if (groups.Count == 2)
					{
						snapshot.Enqueue("Grew");
						groups.Add(new List<string> { "Added" });
					}
				};
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(
					new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);

				child.Add("Absorbed");
				Assert.Equal(("Reset", -1, 0), Assert.Single(notifier.Changes));
				Assert.Equal("Absorbed", source.GetItem(1));

				notifier.Changes.Clear();
				child.Add("Later");
				groups.RemoveAt(0);
				Assert.Equal(new[] { ("Insert", 2, 1), ("Remove", 0, 3) }, notifier.Changes);
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(false, true, true)]
		public async Task AdapterRefreshFromEarlierChildListenerOnlyAbsorbsCountChanges(bool replaceFirst, bool queuedRemoval, bool hasCount)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				ObservableEnumerableGroup child = hasCount ? new ObservableCountedGroup() : new();
				child.Add("First");
				if (queuedRemoval)
					child.Add("Removed on worker");
				var groups = new ObservableCollection<IEnumerable<string>> { child, new List<string> { "Survivor" } };
				var view = new CollectionView { IsGrouped = true, ItemsSource = groups };
				StableIdGroupedAdapter adapter = null;
				var refresh = true;
				child.CollectionChanged += (_, args) =>
				{
					if (refresh && args.Action != NotifyCollectionChangedAction.Remove)
					{
						refresh = false;
						adapter.NotifyDataSetChanged();
					}
				};

				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var groupedAdapter = adapter = new StableIdGroupedAdapter(view);
				using var changes = new ChangeObserver();
				using var removals = new RemovalObserver();
				using var insertions = new InsertionObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(changes);
				adapter.RegisterAdapterDataObserver(removals);
				adapter.RegisterAdapterDataObserver(insertions);
				try
				{
					if (queuedRemoval)
						RunWhileUiQueueIsBlocked(() => child.RemoveAt(1));
					var refreshedChildCount = replaceFirst ? 1 : 2;
					if (replaceFirst)
					{
						child.Replace(0, "Replacement");
						Assert.Equal((0, 1), Assert.Single(changes.Changes));
					}
					else
					{
						child.Add("Absorbed by refresh");
						Assert.Empty(changes.Changes);
					}
					Assert.Equal(1, removals.ResetCount);
					Assert.Empty(insertions.Insertions);
					Assert.Equal(refreshedChildCount + 1, adapter.ItemCount);
					if (queuedRemoval)
						await view.Dispatcher.DispatchAsync(() => Assert.Empty(removals.Removals))
							.WaitAsync(System.TimeSpan.FromSeconds(5));

					child.Add("Published separately");
					Assert.Equal((refreshedChildCount, 1), Assert.Single(insertions.Insertions));
					groups.RemoveAt(0);
					Assert.Equal((0, refreshedChildCount + 1), Assert.Single(removals.Removals));
					Assert.Equal(1, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(insertions);
					adapter.UnregisterAdapterDataObserver(removals);
					adapter.UnregisterAdapterDataObserver(changes);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task RemovingGroupAfterSharedBoundaryInsertionAndMixedNativeChangesUsesPublishedCount()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "a" };
				var second = new List<string> { "b" };
				var groups = new ObservableCollection<List<string>> { first, second, new() { "c" } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					first.Add("x");
					second.Clear();
					second.AddRange(["y", "z"]);
					adapter.NotifyItemInserted(1);
					adapter.NotifyItemRemoved(2);
					adapter.NotifyItemRangeInserted(2, 2);
					observer.Removals.Clear();
					groups.RemoveAt(0);

					Assert.Equal((0, 2), Assert.Single(observer.Removals));
					Assert.Equal(0, observer.ResetCount);
					Assert.Equal(3, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		static void RunWhileUiQueueIsBlocked(System.Action action)
		{
			var mutations = new Task(action);
			var worker = new System.Threading.Thread(() => mutations.RunSynchronously()) { IsBackground = true };
			worker.Start();
			Assert.True(worker.Join(System.TimeSpan.FromSeconds(5)));
			mutations.GetAwaiter().GetResult();
		}

		sealed class ObservableCountedGroup : ObservableEnumerableGroup, ICollection
		{
			int ICollection.Count => ItemsCount;
			bool ICollection.IsSynchronized => false;
			object ICollection.SyncRoot => this;
			void ICollection.CopyTo(System.Array array, int index)
			{
				foreach (var item in this)
					array.SetValue(item, index++);
			}
		}

		class ObservableEnumerableGroup : IEnumerable<string>, INotifyCollectionChanged
		{
			readonly RangeObservableCollection _items = new();

			protected int ItemsCount => _items.Count;
			public int Enumerations { get; private set; }

			public event NotifyCollectionChangedEventHandler CollectionChanged
			{
				add => _items.CollectionChanged += value;
				remove => _items.CollectionChanged -= value;
			}

			public void Add(string item) => _items.Add(item);

			public void RemoveAt(int index) => _items.RemoveAt(index);

			public void Move(int from, int to) => _items.Move(from, to);

			public void MoveRange(int from, int to, int count) => _items.MoveRange(from, to, count);

			public void Replace(int index, string item) => _items[index] = item;

			public void ReplaceWithoutIndex(int index, params string[] items) => _items.ReplaceRange(index, items, indexed: false);

			public void ReplaceRange(int index, params string[] items) => _items.ReplaceRange(index, items);

			public void Refresh() => _items.Refresh();

			public IEnumerator<string> GetEnumerator()
			{
				Enumerations++;
				return _items.GetEnumerator();
			}

			IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

			sealed class RangeObservableCollection : ObservableCollection<string>
			{
				public void MoveRange(int from, int to, int count)
				{
					var moved = new List<string>(count);
					for (int n = 0; n < count; n++)
					{
						moved.Add(Items[from]);
						Items.RemoveAt(from);
					}
					for (int n = 0; n < count; n++)
						Items.Insert(to + n, moved[n]);
					OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, (IList)moved, to, from));
				}

				public void Refresh() => OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));

				public void ReplaceRange(int index, string[] items, bool indexed = true)
				{
					var oldItems = new string[items.Length];
					for (int i = 0; i < items.Length; i++)
					{
						oldItems[i] = Items[index + i];
						Items[index + i] = items[i];
					}

					OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, items, oldItems, indexed ? index : -1));
				}
			}
		}

		[Fact]
		public async Task AdapterRefreshPreservesQueuedResetFromEnumerableGroup()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ObservableEnumerableGroup { "first" };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = new[] { group } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					RunWhileUiQueueIsBlocked(group.Refresh);
					adapter.NotifyDataSetChanged();
					Assert.Equal(1, observer.ResetCount);

					await collectionView.Dispatcher.DispatchAsync(() =>
					{
						Assert.Equal(2, observer.ResetCount);
						Assert.Empty(observer.Changes);
						Assert.Equal(1, adapter.ItemCount);
					}).WaitAsync(System.TimeSpan.FromSeconds(5));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(1, false, false, true, false, false)]
		[InlineData(1, true, false, true, false, false)]
		[InlineData(2, false, false, true, false, false)]
		[InlineData(2, false, true, true, false, false)]
		[InlineData(2, true, true, true, false, false)]
		[InlineData(1, false, true, false, false, false)]
		[InlineData(1, true, true, false, false, false)]
		[InlineData(1, false, true, false, true, false)]
		[InlineData(2, false, true, false, false, false)]
		[InlineData(2, true, true, false, false, false)]
		[InlineData(1, false, true, false, true, true)]
		public async Task AdapterRefreshPreservesOnlyInBoundsQueuedReplacements(
			int replaceCount, bool removeReplacedRow, bool hasPrefix, bool indexed, bool duplicate, bool refreshInPlace)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ObservableEnumerableGroup
				{
					duplicate ? "replacement" : "first", "second", refreshInPlace ? "replacement" : "third"
				};
				var groups = new ObservableCollection<IEnumerable<string>> { group };
				if (hasPrefix)
					groups.Insert(0, new[] { "prefix" });
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var changes = new ChangeObserver();
				using var removals = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(changes);
				adapter.RegisterAdapterDataObserver(removals);
				try
				{
					RunWhileUiQueueIsBlocked(() =>
					{
						var start = 3 - replaceCount;
						if (!indexed)
							group.ReplaceWithoutIndex(start, replaceCount == 1
								? ["replacement"] : ["replacement", "another replacement"]);
						else if (replaceCount == 1)
							group.Replace(start, "replacement");
						else
							group.ReplaceRange(start, "replacement", "another replacement");
						if (removeReplacedRow)
							group.RemoveAt(2);
					});
					adapter.NotifyDataSetChanged();
					Assert.Equal(1, changes.ResetCount);
					Assert.Empty(changes.Changes);

					await collectionView.Dispatcher.DispatchAsync(() =>
					{
						if (duplicate)
							Assert.Equal((1, 1), Assert.Single(changes.Changes));
						else if (removeReplacedRow)
							Assert.Empty(changes.Changes);
						else
							Assert.Equal(((hasPrefix ? 4 : 3) - replaceCount, replaceCount), Assert.Single(changes.Changes));
						Assert.Empty(removals.Removals);
						Assert.Equal(1, changes.ResetCount);
					}).WaitAsync(System.TimeSpan.FromSeconds(5));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(removals);
					adapter.UnregisterAdapterDataObserver(changes);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(true, 0, 3)]
		[InlineData(true, 2, 2)]
		[InlineData(false, 0, 3)]
		[InlineData(false, 1, 3)]
		[InlineData(false, 2, 2)]
		public async Task AdapterRefreshPreservesInBoundsLegacyReplacementRange(bool indexed, int start, int expectedCount)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ObservableEnumerableGroup { "A", "B", "C", "D" };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new IEnumerable<string>[] { new[] { "Prefix" }, group },
				};
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var changes = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(changes);
				try
				{
					RunWhileUiQueueIsBlocked(() =>
					{
						if (indexed)
							group.ReplaceRange(start, "Replacement 1", "Replacement 2");
						else
							group.ReplaceWithoutIndex(start, "Replacement 1", "Replacement 2");
					});
					adapter.NotifyDataSetChanged();
					Assert.Equal(1, changes.ResetCount);
					Assert.Empty(changes.Changes);

					await collectionView.Dispatcher.DispatchAsync(() =>
					{
						Assert.Equal((1 + start, expectedCount), Assert.Single(changes.Changes));
						Assert.Equal(1, changes.ResetCount);
						Assert.Equal(5, adapter.ItemCount);
						Assert.Equal("Replacement 2", adapter.ItemsSource.GetItem(2 + start));
					}).WaitAsync(System.TimeSpan.FromSeconds(5));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(changes);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData("AA", "AA", 0, false, 0, false, false)]
		[InlineData("AAAB", "AAB", 1, false, 1, false, false)]
		[InlineData("AAA", "AA", 1, false, 0, false, false)]
		[InlineData("AAB", "AA", 0, true, -1, false, false)]
		[InlineData("BC", "AA", 0, false, 0, false, false)]
		[InlineData("ABC", "AA", 1, false, 0, false, false)]
		[InlineData("ABC", "AA", 1, false, -1, true, false)]
		[InlineData("BA", "A", 0, false, 0, false, false)]
		[InlineData("BA", "A", 0, false, 0, true, false)]
		[InlineData("AAB", "AA", 0, true, -1, true, false)]
		[InlineData("BCAA", "AA", 0, false, 0, false, false)]
		[InlineData("BCAA", "AA", 0, false, -1, true, false)]
		[InlineData("BA", "A", 0, false, 0, false, true)]
		[InlineData("BA", "A", 0, false, 0, true, true)]
		public async Task AdapterRefreshReplaysCompleteIndexlessReplacementRanges(
			string rows, string range, int start, bool removeRow, int expectedStart, bool strict, bool appendAfterRefresh)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var shared = new string('A', 1);
				var group = new ObservableEnumerableGroup();
				foreach (var row in rows)
					group.Add(row == 'A' ? shared : row == 'B' ? "other" : "another");
				var replacement = new string[range.Length];
				for (int n = 0; n < range.Length; n++)
					replacement[n] = range[n] == 'A' ? shared : "other";

				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = new[] { group } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new ChangeObserver();
				using var insertions = new InsertionObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				adapter.RegisterAdapterDataObserver(insertions);
				const string strictSwitch = "Microsoft.Maui.Controls.Android.UseStrictIndexlessItemReplace";
				System.AppContext.TryGetSwitch(strictSwitch, out var previousStrict);
				try
				{
					System.AppContext.SetSwitch(strictSwitch, strict);
					RunWhileUiQueueIsBlocked(() =>
					{
						group.ReplaceWithoutIndex(start, replacement);
						if (removeRow)
							group.RemoveAt(start);
					});
					adapter.NotifyDataSetChanged();
					if (appendAfterRefresh)
					{
						group.Add("appended");
						Assert.Equal((rows.Length, 1), Assert.Single(insertions.Insertions));
					}
					Assert.Equal(1, observer.ResetCount);
					Assert.Empty(observer.Changes);

					await collectionView.Dispatcher.DispatchAsync(() =>
					{
						if (expectedStart < 0)
							Assert.Empty(observer.Changes);
						else
							Assert.Equal((expectedStart, range.Length), Assert.Single(observer.Changes));
						Assert.Equal(1, observer.ResetCount);
					}).WaitAsync(System.TimeSpan.FromSeconds(5));
				}
				finally
				{
					System.AppContext.SetSwitch(strictSwitch, previousStrict);
					adapter.UnregisterAdapterDataObserver(insertions);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AdapterRefreshRejectsIndexlessReplacementOutsidePublishedRows(bool duplicate)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ObservableEnumerableGroup { "A" };
				if (!duplicate)
					group.Add("D");
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new[] { group }
				};
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var changes = new ChangeObserver();
				using var insertions = new InsertionObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(changes);
				adapter.RegisterAdapterDataObserver(insertions);
				const string strictSwitch = "Microsoft.Maui.Controls.Android.UseStrictIndexlessItemReplace";
				System.AppContext.TryGetSwitch(strictSwitch, out var previousStrict);
				try
				{
					System.AppContext.SetSwitch(strictSwitch, false);
					RunWhileUiQueueIsBlocked(() => group.ReplaceWithoutIndex(0, duplicate ? ["B"] : ["B", "C"]));
					adapter.NotifyDataSetChanged();
					RunWhileUiQueueIsBlocked(() =>
					{
						group.Replace(duplicate ? 0 : 1, "X");
						group.Add("B");
						group.Add(duplicate ? "B" : "C");
					});
					Assert.Empty(changes.Changes);
					Assert.Empty(insertions.Insertions);

					await collectionView.Dispatcher.DispatchAsync(() =>
					{
						var published = duplicate ? 1 : 2;
						Assert.Equal((published - 1, 1), Assert.Single(changes.Changes));
						Assert.Equal(new[] { (published, 1), (published + 1, 1) }, insertions.Insertions);
						Assert.Equal(1, changes.ResetCount);
					}).WaitAsync(System.TimeSpan.FromSeconds(5));
				}
				finally
				{
					System.AppContext.SetSwitch(strictSwitch, previousStrict);
					adapter.UnregisterAdapterDataObserver(insertions);
					adapter.UnregisterAdapterDataObserver(changes);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, 2)]
		[InlineData(true, 2)]
		[InlineData(false, 4)]
		[InlineData(true, 4)]
		[InlineData(false, 5)]
		public async Task AdapterRefreshReplaysInBoundsQueuedMovesUnlessSuppressed(bool suppress, int childCount)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ObservableEnumerableGroup();
				for (int n = 0; n < childCount; n++)
					group.Add(n.ToString());
				var moveRange = childCount > 2;
				var groups = new IEnumerable<string>[] { new[] { "prefix" }, group };
				var view = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(view);
				using var observer = new MoveObserver();
				using var changes = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				adapter.RegisterAdapterDataObserver(changes);
				const string switchName = "Microsoft.Maui.Controls.Android.SuppressQueuedItemMoveAfterRefresh";
				System.AppContext.TryGetSwitch(switchName, out var previousValue);
				try
				{
					System.AppContext.SetSwitch(switchName, suppress);
					RunWhileUiQueueIsBlocked(() =>
					{
						if (moveRange)
						{
							group.MoveRange(0, 2, 2);
							group.MoveRange(2, 0, 2);
						}
						else
						{
							group.Move(0, 1);
							group.Move(1, 0);
						}
					});
					adapter.NotifyDataSetChanged();
					Assert.Equal(1, observer.ResetCount);
					Assert.Empty(observer.Moves);

					await view.Dispatcher.DispatchAsync(() =>
					{
						Assert.Equal(1, observer.ResetCount);
						if (!suppress && !moveRange)
							Assert.Equal(new[] { (1, 2, 1), (2, 1, 1) }, observer.Moves);
						else
							Assert.Empty(observer.Moves);
						if (!suppress && moveRange)
							Assert.Equal(new[] { (1, childCount), (1, childCount) }, changes.Changes);
						else
							Assert.Empty(changes.Changes);
					}).WaitAsync(System.TimeSpan.FromSeconds(5));
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previousValue);
					adapter.UnregisterAdapterDataObserver(changes);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(0, 2)]
		[InlineData(2, 0)]
		public async Task AdapterRefreshDoesNotReplayQueuedMovesOutsidePublishedRows(int from, int to)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				const string switchName = "Microsoft.Maui.Controls.Android.SuppressQueuedItemMoveAfterRefresh";
				System.AppContext.TryGetSwitch(switchName, out var previousValue);
				var group = new ObservableEnumerableGroup { "A", "B", "C" };
				var view = new CollectionView { IsGrouped = true, ItemsSource = new[] { group } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(view);
				using var observer = new MoveObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					System.AppContext.SetSwitch(switchName, false);
					RunWhileUiQueueIsBlocked(() =>
					{
						group.Move(from, to);
						group.RemoveAt(to);
					});
					adapter.NotifyDataSetChanged();
					await view.Dispatcher.DispatchAsync(() =>
					{
						Assert.Empty(observer.Moves);
						Assert.Equal(1, observer.ResetCount);
						Assert.Equal(2, adapter.ItemCount);
					}).WaitAsync(System.TimeSpan.FromSeconds(5));
				}
				finally
				{
					System.AppContext.SetSwitch(switchName, previousValue);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, 1)]
		[InlineData(true, 1)]
		[InlineData(false, 2)]
		[InlineData(true, 2)]
		public async Task AdapterRefreshReplaysQueuedIndexedReplacementsWithoutReenumeratingForEachRow(bool shrinkAfterRefresh, int rangeSize)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				const int rowCount = 128;
				var group = new ObservableEnumerableGroup();
				for (int n = 0; n < rowCount; n++)
					group.Add("old");
				var view = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = rangeSize == 1 ? new[] { group } : new IEnumerable<string>[] { new[] { "prefix" }, group },
				};
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(view);
				using var observer = new ChangeObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					RunWhileUiQueueIsBlocked(() =>
					{
						for (int n = 0; n < rowCount; n += rangeSize)
						{
							if (rangeSize == 1)
								group.Replace(n, "new");
							else
								group.ReplaceRange(n, "new", "new");
						}
					});
					adapter.NotifyDataSetChanged();
					if (shrinkAfterRefresh)
						group.RemoveAt(rowCount - 1);
					var enumerationsAfterRefresh = group.Enumerations;

					await view.Dispatcher.DispatchAsync(() =>
					{
						Assert.Equal((rowCount - (shrinkAfterRefresh ? 1 : 0)) / rangeSize, observer.Changes.Count);
						if (rangeSize == 2)
						{
							Assert.Equal((1, 3), observer.Changes[0]);
							Assert.Equal(shrinkAfterRefresh ? (125, 3) : (127, 2), observer.Changes[^1]);
						}
						Assert.Equal(enumerationsAfterRefresh + (shrinkAfterRefresh ? 1 : 0), group.Enumerations);
						Assert.Equal(1, observer.ResetCount);
					}).WaitAsync(System.TimeSpan.FromSeconds(5));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task AdapterRefreshDoesNotReplayQueuedIndexedReplacementBeforeItsRowIsPublished()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ObservableEnumerableGroup { "A", "B" };
				var view = new CollectionView { IsGrouped = true, ItemsSource = new[] { group } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(view);
				using var changes = new ChangeObserver();
				using var insertions = new InsertionObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(changes);
				adapter.RegisterAdapterDataObserver(insertions);
				try
				{
					RunWhileUiQueueIsBlocked(() =>
					{
						group.Replace(1, "X");
						group.RemoveAt(1);
					});
					adapter.NotifyDataSetChanged();
					RunWhileUiQueueIsBlocked(() => group.Add("Y"));
					await view.Dispatcher.DispatchAsync(() =>
					{
						Assert.Empty(changes.Changes);
						Assert.Equal(1, changes.ResetCount);
						Assert.Equal((1, 1), Assert.Single(insertions.Insertions));
						Assert.Equal(2, adapter.ItemCount);
					}).WaitAsync(System.TimeSpan.FromSeconds(5));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(insertions);
					adapter.UnregisterAdapterDataObserver(changes);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task MovingIgnoredScalarDoesNotReorderGroups()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var groups = new ObservableCollection<object>
				{
					new List<string> { "First" },
					"ignored",
					new List<string> { "Second" },
					new List<string> { "Third" },
					new List<string> { "Fourth" }
				};
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				groups.Move(1, 2);
				Assert.Equal(("Reset", -1, 0), Assert.Single(notifier.Changes));
				Assert.Equal("Second", source.GetItem(1));
				Assert.Equal("Third", source.GetItem(2));
				Assert.Equal("Fourth", source.GetItem(3));

				groups.Add(new List<string> { "Fifth" });
				Assert.Equal("Fifth", source.GetItem(4));
				groups.RemoveAt(5);
				Assert.Equal(4, source.Count);
				Assert.Equal("Fourth", source.GetItem(3));

				groups.Move(0, 3);
				Assert.Equal("Second", source.GetItem(0));
				Assert.Equal("Third", source.GetItem(1));
				Assert.Equal("First", source.GetItem(2));
				Assert.Equal("Fourth", source.GetItem(3));
			});
		}

		[Theory]
		[InlineData(0, 1)]
		[InlineData(1, 0)]
		public async Task MovingGroupRefreshesAfterUnobservedSuffixShrink(int oldIndex, int newIndex)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new ObservableCollection<string> { "First" };
				var second = new ObservableCollection<string> { "Second" };
				var last = new List<string> { "Last" };
				var groups = new ObservableCollection<IList<string>> { first, second, last };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				last.Clear();
				groups.Move(oldIndex, newIndex);
				Assert.Equal(("Reset", -1, 0), Assert.Single(notifier.Changes));
				Assert.Equal(2, source.Count);
				Assert.Equal("Second", source.GetItem(0));
				Assert.Equal("First", source.GetItem(1));

				notifier.Changes.Clear();
				((ObservableCollection<string>)groups[newIndex]).Add("Added");
				Assert.Equal(("Insert", newIndex + 1, 1), Assert.Single(notifier.Changes));
				notifier.Changes.Clear();
				groups.RemoveAt(2);
				Assert.Empty(notifier.Changes);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task MovingGroupsLaysOutUnobservedSuffixSizeChange(bool grow)
		{
			SetupBuilder();

			var last = new List<string> { "Last" };
			var groups = new ObservableCollection<List<string>>
			{
				new() { "First" },
				new() { "Second" },
				last
			};
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				HeightRequest = 300,
				WidthRequest = 300
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				LayoutAndGetViewHolder(recyclerView);
				Assert.Equal(3, recyclerView.GetLayoutManager().ItemCount);

				if (grow)
					last.Add("Added");
				else
					last.Clear();
				groups.Move(0, 1);

				// Exercise layout before a later removal could hide the missing notification.
				LayoutAndGetViewHolder(recyclerView);
				await WaitForUIUpdate(collectionView.Frame, collectionView);
				var expectedCount = grow ? 4 : 2;
				Assert.Equal(expectedCount, recyclerView.GetAdapter().ItemCount);
				Assert.Equal(expectedCount, recyclerView.GetLayoutManager().ItemCount);
				var source = Assert.IsAssignableFrom<IItemsViewAdapter>(recyclerView.GetAdapter()).ItemsSource;
				Assert.Equal("Second", source.GetItem(0));
				Assert.Equal("First", source.GetItem(1));
				if (grow)
				{
					Assert.Equal("Last", source.GetItem(2));
					Assert.Equal("Added", source.GetItem(3));
				}
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(false, false, true)]
		public async Task ReplacingGroupUsesRangeChangeOnlyForConsistentCounts(bool changeReplacementSize, bool changeSuffixSize, bool changeOldSize)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First" };
				var last = new List<string> { "Last" };
				var replacement = new List<string> { "Replacement" };
				var groups = new ObservableCollection<IList<string>> { first, last };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				if (changeSuffixSize)
					last.Clear();
				if (changeReplacementSize)
					replacement.Add("Added");
				if (changeOldSize)
					first.Add("Unreported");
				groups[0] = replacement;

				Assert.Equal(changeReplacementSize || changeSuffixSize ? ("Reset", -1, 0) : ("Change", 0, 1),
					Assert.Single(notifier.Changes));
				Assert.Equal(replacement.Count + last.Count, source.Count);
				Assert.Equal("Replacement", source.GetItem(0));
				notifier.Changes.Clear();

				groups.RemoveAt(0);
				Assert.Equal(("Remove", 0, replacement.Count), Assert.Single(notifier.Changes));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReplacingGroupRefreshesSurvivingEnumerableSnapshot(bool changeSize)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var snapshot = new Queue<string>(new[] { "Old" });
				var groups = new ObservableCollection<IEnumerable<string>>
				{
					snapshot, new List<string> { "Middle" }, new List<string> { "Last" }
				};
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier) { HasHeader = true };

				snapshot.Dequeue();
				snapshot.Enqueue("New");
				if (changeSize)
					snapshot.Enqueue("Added");
				groups[2] = new List<string> { "Replacement" };

				Assert.Equal(changeSize ? ("Reset", -1, 0) : ("Change", 1, 3), Assert.Single(notifier.Changes));
				Assert.Equal("New", source.GetItem(1));
				Assert.Equal("Replacement", source.GetItem(source.Count - 1));
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, true)]
		[InlineData(false, true, true)]
		[InlineData(true, false, true)]
		public async Task AddingGroupOnlyNotifiesRematerializedTextWhenNeeded(bool templated, bool changeText, bool customRow)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var text = 'A';
				var groups = new ObservableCollection<IEnumerable<object>> { Snapshot() };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
				};
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);
				var original = source.GetItem(0);

				if (changeText)
					text = 'B';
				groups.Add(new List<string> { "New group" });

				Assert.NotSame(original, source.GetItem(0));
				Assert.Equal(changeText ? "B" : "A", source.GetItem(0).ToString());
				Assert.Contains(("Insert", 1, 1), notifier.Changes);
				if (changeText)
				{
					Assert.Contains(("Change", 0, 1), notifier.Changes);
					Assert.Equal(2, notifier.Changes.Count);
				}
				else
					Assert.Single(notifier.Changes);

				IEnumerable<object> Snapshot()
				{
					yield return customRow ? new SnapshotTextRow(text) : new string(text, 1);
				}
			});
		}

		sealed class SnapshotTextRow(char text)
		{
			public override string ToString() => text.ToString();
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AddingGroupNotifiesTemplatedDecimalOnlyWhenItsRepresentationChanges(bool changeScale)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var row = 1.0m;
				var groups = new ObservableCollection<IEnumerable<object>> { Snapshot() };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemTemplate = new DataTemplate(static () => new Label()),
				}, notifier);

				if (changeScale)
					row = 1.00m;
				groups.Add(new[] { "New group" });

				Assert.Equal(changeScale ? [("Insert", 1, 1), ("Change", 0, 1)] : new[] { ("Insert", 1, 1) }, notifier.Changes);

				IEnumerable<object> Snapshot()
				{
					yield return row;
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task RemovingMultipleMutatedGroupsPreservesReportedCounts(bool initiallyPopulated, bool reinsertFirstGroup)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = initiallyPopulated ? new List<string> { "First" } : new List<string>();
				var second = initiallyPopulated ? new List<string> { "Second" } : new List<string>();
				var groups = new ObservableCollection<IList<string>> { first, second };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = new DataTemplate(() => new Label()),
					GroupFooterTemplate = new DataTemplate(() => new Label())
				};
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier) { HasHeader = true };
				var oldCount = initiallyPopulated ? 3 : 2;

				if (initiallyPopulated)
				{
					first.Clear();
					second.Clear();
				}
				else
				{
					first.Add("Added first");
					second.Add("Added second");
				}

				groups.RemoveAt(0);
				Assert.Equal(("Remove", 1, oldCount), Assert.Single(notifier.Changes));
				notifier.Changes.Clear();

				if (reinsertFirstGroup)
				{
					groups.Insert(0, first);
					Assert.Equal(("Insert", 1, first.Count + 2), Assert.Single(notifier.Changes));
					notifier.Changes.Clear();
				}

				var secondIndex = reinsertFirstGroup ? 1 : 0;
				var secondPosition = reinsertFirstGroup ? first.Count + 3 : 1;
				groups.RemoveAt(secondIndex);
				Assert.Equal(("Remove", secondPosition, oldCount), Assert.Single(notifier.Changes));
			});
		}

		[Theory]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true, true)]
		public async Task GroupDecorationsDoNotTriggerAutomaticScroll(ItemsUpdatingScrollMode mode, bool hasGroupHeader, bool hasGroupFooter)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var groups = new ObservableCollection<ObservableCollection<string>> { new() };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					ItemsUpdatingScrollMode = mode,
					GroupHeaderTemplate = hasGroupHeader ? new DataTemplate(() => new Label()) : null,
					GroupFooterTemplate = hasGroupFooter ? new DataTemplate(() => new Label()) : null
				};
				var handler = CreateHandler<ScrollRecordingCollectionViewHandler>(collectionView);
				var recyclerView = Assert.IsType<ScrollRecordingRecyclerView>(handler.PlatformView);

				try
				{
					LayoutAndGetViewHolder(recyclerView);
					recyclerView.Requests.Clear();
					groups.Add(new ObservableCollection<string>());
					Assert.Empty(recyclerView.Requests);

					groups[0].Add("Item");
					var request = Assert.Single(recyclerView.Requests);
					Assert.Equal(0, request.Index);
					Assert.Equal(-1, request.GroupIndex);
					recyclerView.Requests.Clear();

					groups[0].Clear();
					groups.Add(new ObservableCollection<string>());
					Assert.Empty(recyclerView.Requests);
				}
				finally
				{
					collectionView.Handler = null;
				}
			});
		}

		[Fact]
		public async Task KeepItemsInViewDoesNotEnumerateGroupsAfterFirstDataItem()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new ObservableCollection<string> { "First" };
				var suffix = new EnumerationCountingItems("Suffix");
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new ObservableCollection<IEnumerable<string>> { first, suffix },
					ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView
				};
				var handler = CreateHandler<ScrollRecordingCollectionViewHandler>(collectionView);
				var recyclerView = Assert.IsType<ScrollRecordingRecyclerView>(handler.PlatformView);

				try
				{
					LayoutAndGetViewHolder(recyclerView);
					var initialCount = suffix.EnumerationCount;
					recyclerView.Requests.Clear();

					first.Add("Inserted");

					var request = Assert.Single(recyclerView.Requests);
					Assert.Equal(0, request.Index);
					Assert.Equal(-1, request.GroupIndex);
					Assert.Equal(initialCount, suffix.EnumerationCount);
				}
				finally
				{
					collectionView.Handler = null;
				}
			});
		}

		[Fact]
		public async Task KeepItemsInViewStopsUngroupedCheckAtFirstItem()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var items = new EnumerationCountingItems("First", "Second", "Third");
				var collectionView = new CollectionView
				{
					ItemsSource = items,
					ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView
				};
				var handler = CreateHandler<ScrollRecordingCollectionViewHandler>(collectionView);
				var recyclerView = Assert.IsType<ScrollRecordingRecyclerView>(handler.PlatformView);

				try
				{
					LayoutAndGetViewHolder(recyclerView);
					var initialCount = items.ItemsVisited;
					recyclerView.Requests.Clear();

					recyclerView.AdjustScrollForItemUpdate(itemsInserted: true);

					var request = Assert.Single(recyclerView.Requests);
					Assert.Equal(0, request.Index);
					Assert.Equal(-1, request.GroupIndex);
					Assert.Equal(1, items.ItemsVisited - initialCount);
				}
				finally
				{
					collectionView.Handler = null;
				}
			});
		}

		[Theory]
		[InlineData(false, 1, 2)]
		[InlineData(false, 2, 2)]
		[InlineData(true, 2, 1)]
		public async Task MovingOrReplacingGroupsDoesNotReenumerateObservableGroup(bool replace, int observableIndex, int changedCount)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var observable = new EnumerationCountingItems("Observable");
				var groups = new ObservableCollection<IEnumerable<string>>
				{
					new List<string> { "First" },
					new List<string> { "Second" }
				};
				groups.Insert(observableIndex, observable);
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);
				var initialCount = observable.EnumerationCount;

				if (replace)
					groups[0] = new List<string> { "Replacement" };
				else
					groups.Move(1, 0);

				Assert.Equal(("Change", 0, changedCount), Assert.Single(notifier.Changes));
				Assert.Equal(initialCount, observable.EnumerationCount);
			});
		}

		[Fact]
		public async Task ReplacingMultipleRowsOnlyReadsEnoughOfObservableSuffixToCheckBounds()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var observable = new EnumerationCountingItems(Enumerable.Repeat("Observable", 100).ToArray());
				var groups = new ObservableCollection<IEnumerable<string>>
				{
					new List<string> { "First", "Second" },
					observable
				};
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);
				var initialVisits = observable.ItemsVisited;

				groups[0] = new List<string> { "Replacement 1", "Replacement 2" };

				Assert.Equal(("Change", 0, 4), Assert.Single(notifier.Changes));
				Assert.Equal(2, observable.ItemsVisited - initialVisits);
			});
		}

		[Fact]
		public async Task ReplacingMultipleRowsRejectsRangeBeyondLiveObservableSuffix()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var suffix = new ObservableEnumerableGroup { "Kept", "Removed" };
				var groups = new ObservableCollection<IEnumerable<string>>
				{
					new List<string> { "First", "Second" },
					suffix
				};
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				RunWhileUiQueueIsBlocked(() => suffix.RemoveAt(1));
				Assert.Empty(notifier.Changes);

				groups[0] = new List<string> { "Replacement 1", "Replacement 2" };

				Assert.Equal(("Change", 0, 2), Assert.Single(notifier.Changes));
				await collectionView.Dispatcher.DispatchAsync(() =>
					Assert.Equal(new[] { ("Change", 0, 2), ("Remove", 3, 1) }, notifier.Changes))
					.WaitAsync(System.TimeSpan.FromSeconds(5));
			});
		}

		[Fact]
		public async Task MovingObservableGroupStillDetectsSilentShrinkInSwappedGroup()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var plain = new List<string> { "Plain" };
				var groups = new ObservableCollection<IEnumerable<string>> { plain, new EnumerationCountingItems("Observable") };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(collectionView, notifier);

				plain.Clear();
				groups.Move(1, 0);

				Assert.Equal(("Reset", -1, 0), Assert.Single(notifier.Changes));
				Assert.Equal(1, source.Count);
				Assert.Equal("Observable", source.GetItem(0));
			});
		}

		sealed class EnumerationCountingItems : IEnumerable<string>, INotifyCollectionChanged
		{
			readonly string[] _items;

			public EnumerationCountingItems(params string[] items)
			{
				_items = items;
			}

			public event NotifyCollectionChangedEventHandler CollectionChanged
			{
				add { }
				remove { }
			}

			public int EnumerationCount { get; private set; }
			public int ItemsVisited { get; private set; }

			public IEnumerator<string> GetEnumerator()
			{
				EnumerationCount++;
				foreach (var item in _items)
				{
					ItemsVisited++;
					yield return item;
				}
			}

			IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
		}

		class ScrollRecordingCollectionViewHandler : CollectionViewHandler
		{
			protected override RecyclerView CreatePlatformView() =>
				new ScrollRecordingRecyclerView(Context, GetItemsLayout, CreateAdapter);
		}

		class ScrollRecordingRecyclerView : MauiRecyclerView<ReorderableItemsView,
			GroupableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>, IGroupableItemsViewSource>
		{
			public readonly List<ScrollToRequestEventArgs> Requests = new();

			public ScrollRecordingRecyclerView(Context context, System.Func<IItemsLayout> getItemsLayout,
				System.Func<GroupableItemsViewAdapter<ReorderableItemsView, IGroupableItemsViewSource>> getAdapter)
				: base(context, getItemsLayout, getAdapter)
			{
			}

			public override void ScrollTo(ScrollToRequestEventArgs args) => Requests.Add(args);
		}

		[Theory]
		[InlineData(false, false, 1, false)]
		[InlineData(true, false, 1, false)]
		[InlineData(true, true, 1, false)]
		[InlineData(true, false, 2, false)]
		[InlineData(true, false, 1, true)]
		public async Task RemovingGroupAfterNativeCrossGroupMoveUsesPublishedCount(bool forward, bool decoratedEmptyDestination, int moves, bool samePosition)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "First", "Middle" };
				if (moves > 1)
					first.Add("Prior to batch");
				var second = decoratedEmptyDestination ? new List<string>() : new List<string> { "Second" };
				var groups = new ObservableCollection<List<string>> { first, second };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = decoratedEmptyDestination ? new DataTemplate(() => new Label()) : null,
					GroupFooterTemplate = decoratedEmptyDestination ? new DataTemplate(() => new Label()) : null
				};
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					if (forward)
					{
						for (int n = 0; n < moves; n++)
						{
							second.Insert(samePosition ? 0 : second.Count, first[1]);
							first.RemoveAt(1);
						}
						for (int n = 0; n < moves; n++)
							adapter.NotifyItemMoved(decoratedEmptyDestination ? 2 : 1,
								decoratedEmptyDestination ? 4 : samePosition ? 1 : moves + 1);
					}
					else
					{
						first.Insert(0, second[0]);
						second.RemoveAt(0);
						adapter.NotifyItemMoved(2, 0);
					}

					groups.RemoveAt(0);
					var decorations = decoratedEmptyDestination ? 2 : 0;
					Assert.Equal((0, first.Count + decorations), Assert.Single(observer.Removals));
					Assert.Equal(second.Count + decorations, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task RemovingGroupAfterAmbiguousNativeCrossGroupMovesUsesPublishedCounts()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A0", "A1", "A2" };
				var second = new List<string> { "B" };
				var third = new List<string> { "C" };
				var groups = new ObservableCollection<List<string>> { first, second, third };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					second.Add(first[1]);
					third.Insert(0, first[2]);
					first.RemoveRange(1, 2);
					adapter.NotifyItemMoved(1, 3);
					adapter.NotifyItemMoved(1, 3);
					Assert.Equal(0, observer.ResetCount);

					groups.RemoveAt(0);
					Assert.Equal((0, 1), Assert.Single(observer.Removals));
					Assert.Equal(4, adapter.ItemCount);

					groups.RemoveAt(0);
					Assert.Equal(new[] { (0, 1), (0, 2) }, observer.Removals);
					Assert.Equal(2, adapter.ItemCount);

					groups.RemoveAt(0);
					Assert.Equal(new[] { (0, 1), (0, 2), (0, 2) }, observer.Removals);
					Assert.Equal(0, observer.ResetCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(false, false, true)]
		public async Task RemovingGroupAfterNativeMovesToThreeEmptyDestinations(bool strict, bool unpublishedInsertion, bool unpublishedTransfer)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const string legacySwitch = "Microsoft.Maui.Controls.Android.UseStrictAmbiguousGroupMoveCounts";
				System.AppContext.TryGetSwitch(legacySwitch, out var previous);
				var source = new List<string> { "A0", "A1", "A2", "A3" };
				var groups = new ObservableCollection<List<string>> { source, new(), new(), new(), new() { "E" }, new() { "F" } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					System.AppContext.SetSwitch(legacySwitch, strict);
					groups[1].Add(source[3]);
					groups[2].Add(source[1]);
					groups[3].Add(source[2]);
					if (unpublishedInsertion)
						groups[3].Add("Unpublished");
					if (unpublishedTransfer)
					{
						groups[5].Add(groups[4][0]);
						groups[4].Clear();
					}
					source.RemoveRange(1, 3);
					adapter.NotifyItemMoved(1, 3);
					adapter.NotifyItemMoved(1, 3);

					groups.RemoveAt(0);

					if (!strict && !unpublishedInsertion && !unpublishedTransfer)
					{
						Assert.Equal((0, 1), Assert.Single(observer.Removals));
						Assert.Equal(0, observer.ResetCount);
					}
					else
					{
						Assert.Empty(observer.Removals);
						Assert.Equal(1, observer.ResetCount);
					}
				}
				finally
				{
					System.AppContext.SetSwitch(legacySwitch, previous);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task RemovingGroupsAfterThreeNativeMovesThroughTransitGroupsUsesPublishedCounts()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A0", "A1" };
				var second = new List<string> { "B0", "B1", "B2" };
				var third = new List<string> { "C0", "C1", "C2" };
				var fourth = new List<string> { "D0" };
				var groups = new ObservableCollection<List<string>> { first, second, third, fourth };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					second.Insert(1, first[1]);
					first.RemoveAt(1);
					third.Insert(1, second[3]);
					second.RemoveAt(3);
					fourth.Add(third[3]);
					third.RemoveAt(3);

					adapter.NotifyItemMoved(1, 2);
					adapter.NotifyItemMoved(4, 5);
					adapter.NotifyItemMoved(7, 8);

					groups.RemoveAt(0);
					groups.RemoveAt(2);
					Assert.Equal(new[] { (0, 1), (6, 2) }, observer.Removals);
					Assert.Equal(0, observer.ResetCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(0, true)]
		[InlineData(1, true)]
		[InlineData(3, true)]
		[InlineData(1, false)]
		public async Task RemovingGroupAfterNativeMovesThroughDecoratedTransitGroup(int insertionIndex, bool completeBatch)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A0", "A1" };
				var transit = new List<string> { "B0", "B1", "B2" };
				var last = new List<string> { "C0" };
				var groups = new ObservableCollection<List<string>> { first, transit, last };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = new DataTemplate(() => new Label()),
					GroupFooterTemplate = new DataTemplate(() => new Label())
				};
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					transit.Insert(insertionIndex, first[1]);
					first.RemoveAt(1);
					var outgoingIndex = transit.IndexOf("B2");
					last.Add(transit[outgoingIndex]);
					transit.RemoveAt(outgoingIndex);

					adapter.NotifyItemMoved(2, 4 + insertionIndex);
					if (completeBatch)
						adapter.NotifyItemMoved(4 + outgoingIndex, 10);
					groups.RemoveAt(0);

					if (completeBatch)
					{
						Assert.Equal((0, 3), Assert.Single(observer.Removals));
						Assert.Equal(0, observer.ResetCount);
					}
					else
					{
						Assert.Empty(observer.Removals);
						Assert.Equal(1, observer.ResetCount);
					}
					Assert.Equal(9, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task RemovingGroupAfterNativeMoveToUndecoratedBoundary(bool transitBatch, bool completeBatch)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A0", "A1" };
				var transit = new List<string> { "B0", "B1" };
				var separator = new List<string> { "C0" };
				var last = new List<string> { "D0" };
				var groups = new ObservableCollection<List<string>> { first, transit, separator, last };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					transit.Add(first[1]);
					first.RemoveAt(1);
					if (transitBatch)
					{
						last.Add(transit[0]);
						transit.RemoveAt(0);
					}

					adapter.NotifyItemMoved(1, 3);
					if (transitBatch && completeBatch)
						adapter.NotifyItemMoved(1, 5);
					groups.RemoveAt(0);

					if (completeBatch)
						Assert.Equal((0, 1), Assert.Single(observer.Removals));
					else
						Assert.Empty(observer.Removals);
					Assert.Equal(completeBatch ? 0 : 1, observer.ResetCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(true, true, true, true)]
		[InlineData(false, true, true, true)]
		[InlineData(false, true, true, false)]
		[InlineData(false, true, false, true)]
		[InlineData(false, false, true, true)]
		[InlineData(false, true, false, false)]
		[InlineData(false, false, false, false)]
		public async Task NativeMovePreservesUnfinishedStructuralBatchWhenItsBoundariesRemainValid(
			bool moveBeforeBatch, bool preservesBoundaries, bool groupHeaders, bool groupFooters)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "M0", "M1" };
				var second = new List<string> { "N" };
				var last = new List<string> { "A" };
				var groups = new ObservableCollection<List<string>> { first, second, last };
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = groupHeaders ? new DataTemplate(() => new Label()) : null,
					GroupFooterTemplate = groupFooters ? new DataTemplate(() => new Label()) : null
				};
				var decorations = (groupHeaders ? 1 : 0) + (groupFooters ? 1 : 0);
				var lastGroupStart = first.Count + second.Count + 2 * decorations;
				var firstRow = lastGroupStart + (groupHeaders ? 1 : 0);
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					last.Add("X");
					adapter.NotifyItemRangeInserted(firstRow + 1, 2);
					if (moveBeforeBatch)
					{
						second.Add(first[1]);
						first.RemoveAt(1);
						adapter.NotifyItemMoved(2, 5);
					}
					else
					{
						last.Reverse();
						adapter.NotifyItemMoved(firstRow + 1, preservesBoundaries ? firstRow : firstRow - 1);
					}
					adapter.NotifyItemRemoved(firstRow + 2);
					observer.Removals.Clear();

					groups.RemoveAt(2);

					if (preservesBoundaries)
						Assert.Equal((lastGroupStart, 2 + decorations), Assert.Single(observer.Removals));
					else
						Assert.Empty(observer.Removals);
					Assert.Equal(preservesBoundaries ? 0 : 1, observer.ResetCount);
					Assert.Equal(lastGroupStart, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(false, false, true)]
		public async Task NativeMoveAcrossAmbiguousUndecoratedBoundaryPreservesPublishedRemoval(bool strict, bool unpublished, bool noOp)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "a", "b" };
				var second = new List<string> { "c", "d" };
				var last = new List<string> { "e" };
				var groups = new ObservableCollection<List<string>> { first, second };
				if (unpublished)
					groups.Add(last);
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				const string strictSwitch = "Microsoft.Maui.Controls.Android.UseStrictAmbiguousGroupMoveCounts";
				System.AppContext.TryGetSwitch(strictSwitch, out var previousStrict);
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					System.AppContext.SetSwitch(strictSwitch, strict);
					if (unpublished)
						last.Add("unpublished");
					second.Insert(0, noOp ? "x" : "y");
					second.Insert(1, noOp ? "y" : "x");
					second.RemoveAt(3);
					adapter.NotifyItemRangeInserted(2, 2);
					adapter.NotifyItemMoved(2, noOp ? 2 : 3);
					adapter.NotifyItemRemoved(5);
					observer.Removals.Clear();

					groups.RemoveAt(1);

					if (strict || unpublished)
						Assert.Empty(observer.Removals);
					else
						Assert.Equal((2, 3), Assert.Single(observer.Removals));
					Assert.Equal(strict || unpublished ? 1 : 0, observer.ResetCount);
					Assert.Equal(unpublished ? 4 : 2, adapter.ItemCount);
				}
				finally
				{
					System.AppContext.SetSwitch(strictSwitch, previousStrict);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task NativeMoveWithinGrowingGroupCanPublishUndecoratedBoundaryShift(bool strict, bool unpublished)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "a", "b", "c" };
				var second = new List<string> { "d" };
				var last = new List<string> { "e" };
				var groups = new ObservableCollection<List<string>> { first, second, last };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				const string strictSwitch = "Microsoft.Maui.Controls.Android.UseStrictAmbiguousGroupMoveCounts";
				System.AppContext.TryGetSwitch(strictSwitch, out var previousStrict);
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					System.AppContext.SetSwitch(strictSwitch, strict);
					second.AddRange(first.GetRange(1, 2));
					first.RemoveRange(1, 2);
					if (unpublished)
						last.Add("unpublished");
					adapter.NotifyItemMoved(3, 1);

					groups.RemoveAt(0);

					if (strict || unpublished)
						Assert.Empty(observer.Removals);
					else
						Assert.Equal((0, 1), Assert.Single(observer.Removals));
					Assert.Equal(strict || unpublished ? 1 : 0, observer.ResetCount);
					Assert.Equal(unpublished ? 5 : 4, adapter.ItemCount);
				}
				finally
				{
					System.AppContext.SetSwitch(strictSwitch, previousStrict);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task ReorderDoesNotReconcileUnrelatedSilentCountDeltas()
		{
			SetupBuilder();

			var first = new List<string> { "Silent removal", "Moved" };
			var second = new List<string> { "Existing" };
			var groups = new ObservableCollection<List<string>> { first, second };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				CanReorderItems = true,
				CanMixGroups = true,
				GroupHeaderTemplate = new DataTemplate(() => new Label())
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var adapter = handler.PlatformView.GetAdapter();
				using var observer = new RemovalObserver();
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					first.RemoveAt(0);
					second.Add("Silent insertion");
					Assert.True(Assert.IsAssignableFrom<IItemTouchHelperAdapter>(adapter).OnItemMove(1, 3));

					groups.RemoveAt(0);
					Assert.Equal((0, 2), Assert.Single(observer.Removals));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					collectionView.Handler = null;
				}
			});
		}

		[Fact]
		public async Task NativeMoveInDisjointGroupPreservesPendingContentCoverage()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "a", "b", "c" };
				var second = new List<string> { "d" };
				var third = new List<string> { "e", "f" };
				var groups = new ObservableCollection<List<string>> { first, second, third };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					second.AddRange(first.GetRange(1, 2));
					first.RemoveRange(1, 2);
					third.Reverse();
					adapter.NotifyItemChanged(1);
					adapter.NotifyItemMoved(4, 5);
					adapter.NotifyItemRangeChanged(2, 2);

					groups.RemoveAt(0);

					Assert.Equal((0, 1), Assert.Single(observer.Removals));
					Assert.Equal(0, observer.ResetCount);
					Assert.Equal(5, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task NativeMoveInSurvivingPrefixPreservesPendingContentCoverage(bool completeCoverage, bool unpublishedTransfer)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "a", "b", "c", "d" };
				var second = new List<string> { "e" };
				var groups = new ObservableCollection<List<string>> { first, second };
				if (unpublishedTransfer)
				{
					groups.Add(["f", "g"]);
					groups.Add(["h"]);
				}
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					second.AddRange(first.GetRange(2, 2));
					first.RemoveRange(2, 2);
					first.Reverse();
					adapter.NotifyItemChanged(2);
					adapter.NotifyItemMoved(0, 1);
					if (completeCoverage)
						adapter.NotifyItemRangeChanged(3, 2);
					if (unpublishedTransfer)
					{
						groups[3].Add(groups[2][1]);
						groups[2].RemoveAt(1);
					}

					groups.RemoveAt(0);

					if (completeCoverage && !unpublishedTransfer)
					{
						Assert.Equal((0, 2), Assert.Single(observer.Removals));
						Assert.Equal(0, observer.ResetCount);
					}
					else
					{
						Assert.Empty(observer.Removals);
						Assert.Equal(1, observer.ResetCount);
					}
					Assert.Equal(unpublishedTransfer ? 6 : 3, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeMoveWithinUnchangedSuffixPreservesUnfinishedStructuralBatch(bool hasSeparator)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "a", "b" };
				var last = new List<string> { "c", "d" };
				var groups = new ObservableCollection<List<string>> { first, last };
				if (hasSeparator)
					groups.Insert(1, ["m"]);
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					first.RemoveAt(1);
					first.AddRange(["x", "y"]);
					last.Reverse();
					adapter.NotifyItemRemoved(1);
					var suffixStart = hasSeparator ? 2 : 1;
					adapter.NotifyItemMoved(suffixStart + 1, suffixStart);
					adapter.NotifyItemRangeInserted(1, 2);
					observer.Removals.Clear();

					groups.RemoveAt(0);

					Assert.Equal((0, 3), Assert.Single(observer.Removals));
					Assert.Equal(0, observer.ResetCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task IdenticalNestedNativeMovePublishesBothGroupTransfers()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A0", "A1", "A2" };
				var second = new List<string> { "B0" };
				var groups = new ObservableCollection<List<string>> { first, second };
				var view = new CollectionView { IsGrouped = true, ItemsSource = groups, CanReorderItems = true, CanMixGroups = true };
				var handler = CreateHandler<CollectionViewHandler>(view);
				var adapter = handler.PlatformView.GetAdapter();
				using var moves = new MoveObserver();
				using var removals = new RemovalObserver();
				moves.AfterMove = () =>
				{
					moves.AfterMove = null;
					second.Add(first[1]);
					first.RemoveAt(1);
					adapter.NotifyItemMoved(1, 3);
				};
				adapter.RegisterAdapterDataObserver(removals);
				adapter.RegisterAdapterDataObserver(moves);
				try
				{
					Assert.True(Assert.IsAssignableFrom<IItemTouchHelperAdapter>(adapter).OnItemMove(1, 3));
					Assert.Equal(new[] { (1, 3, 1), (1, 3, 1) }, moves.Moves);

					groups.RemoveAt(0);

					Assert.Equal((0, 1), Assert.Single(removals.Removals));
					Assert.Equal(0, removals.ResetCount);
					Assert.Equal(3, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(moves);
					adapter.UnregisterAdapterDataObserver(removals);
					view.Handler = null;
				}
			});
		}

		[Fact]
		public async Task RemovingGroupAfterReorderUsesCurrentItemCount()
		{
			SetupBuilder();

			var first = new ObservableCollection<string> { "Item" };
			var second = new ObservableCollection<string>();
			var groups = new ObservableCollection<ObservableCollection<string>> { first, second };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				CanReorderItems = true,
				CanMixGroups = true,
				GroupHeaderTemplate = new DataTemplate(() => new Label())
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var adapter = handler.PlatformView.GetAdapter();
				using var observer = new RemovalObserver();
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					Assert.True(Assert.IsAssignableFrom<IItemTouchHelperAdapter>(adapter).OnItemMove(1, 2));
					Assert.Empty(first);
					Assert.Equal(new[] { "Item" }, second);

					groups.RemoveAt(0);
					Assert.Equal((0, 1), Assert.Single(observer.Removals));
					observer.Removals.Clear();

					groups.RemoveAt(0);
					Assert.Equal((0, 2), Assert.Single(observer.Removals));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					collectionView.Handler = null;
				}
			});
		}

		[Theory]
		[InlineData("undecorated", 2)]
		[InlineData("insert then remove twice", 1)]
		[InlineData("remove then insert", 3)]
		[InlineData("decorated remove then insert", 5)]
		[InlineData("decorated start", 4)]
		[InlineData("decorated footer grow", 4)]
		[InlineData("decorated footer shrink", 3)]
		[InlineData("ambiguous moves", 1)]
		public async Task RemovingGroupAfterNativeBatchUsesPublishedCounts(string scenario, int removedRows)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var moves = scenario == "ambiguous moves";
				var decorated = scenario.StartsWith("decorated", System.StringComparison.Ordinal);
				var removesBeforeInsert = scenario is "remove then insert" or "decorated remove then insert";
				var first = moves || removesBeforeInsert || scenario is "decorated footer shrink" or "insert then remove twice"
					? new List<string> { "A0", "A1" } : new List<string> { "A" };
				var second = moves ? new List<string> { "B0", "B1", "B2" } : new List<string> { "B" };
				var third = new List<string> { "C" };
				var groups = new ObservableCollection<List<string>> { first, second };
				if (moves)
					groups.Add(third);

				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = decorated ? new DataTemplate(() => new Label()) : null,
					GroupFooterTemplate = decorated ? new DataTemplate(() => new Label()) : null,
				});
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					if (moves)
					{
						second.Insert(1, first[1]);
						first.RemoveAt(1);
						third.Add(second[3]);
						second.RemoveAt(3);
						adapter.NotifyItemMoved(1, 2);
						adapter.NotifyItemMoved(4, 5);
					}
					else if (scenario == "decorated start")
					{
						first.InsertRange(0, ["X", "Y"]);
						first.RemoveAt(2);
						adapter.NotifyItemRangeInserted(1, 2);
						adapter.NotifyItemRemoved(3);
					}
					else if (scenario == "decorated footer grow")
					{
						first.AddRange(["X", "Y"]);
						first.RemoveAt(2);
						adapter.NotifyItemRangeInserted(2, 2);
						adapter.NotifyItemRemoved(3);
					}
					else if (scenario == "decorated footer shrink")
					{
						first.Add("X");
						first.RemoveRange(1, 2);
						adapter.NotifyItemInserted(3);
						adapter.NotifyItemRangeRemoved(2, 2);
					}
					else if (scenario == "insert then remove twice")
					{
						first.Add("X");
						first.RemoveRange(0, 2);
						adapter.NotifyItemInserted(2);
						adapter.NotifyItemRemoved(0);
						adapter.NotifyItemRemoved(0);
					}
					else if (removesBeforeInsert)
					{
						first.RemoveAt(1);
						first.AddRange(["X", "Y"]);
						var position = decorated ? 2 : 1;
						adapter.NotifyItemRemoved(position);
						adapter.NotifyItemRangeInserted(position, 2);
					}
					else
					{
						first.AddRange(["X", "Y"]);
						first.RemoveAt(0);
						adapter.NotifyItemRangeInserted(1, 2);
						adapter.NotifyItemRemoved(0);
					}

					observer.Removals.Clear();
					Assert.Equal(0, observer.ResetCount);
					groups.RemoveAt(0);
					Assert.Equal(0, observer.ResetCount);
					Assert.Equal((0, removedRows), Assert.Single(observer.Removals));
					Assert.Equal(moves ? 5 : decorated ? 3 : 1, adapter.ItemCount);

					if (moves)
					{
						groups.RemoveAt(1);
						Assert.Equal(new[] { (0, 1), (3, 2) }, observer.Removals);
						Assert.Equal(0, observer.ResetCount);
					}
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(true, true, null)]
		[InlineData(true, false, null)]
		[InlineData(false, true, null)]
		[InlineData(true, true, false)]
		[InlineData(true, true, true)]
		public async Task NativeRangeChangesMustCoverBothShiftedGroupBoundaries(bool firstRange, bool lastRange, bool? insertBefore)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A", "B", "C" };
				var second = new List<string> { "D" };
				var observed = new ObservableCollection<string> { "Observed" };
				var groups = new ObservableCollection<IList<string>> { first, second };
				if (insertBefore == true)
					groups.Insert(0, observed);
				else if (insertBefore == false)
					groups.Add(observed);
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				using var insertions = new InsertionObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				adapter.RegisterAdapterDataObserver(insertions);
				try
				{
					second.AddRange(first.GetRange(1, 2));
					first.RemoveRange(1, 2);
					var offset = insertBefore == true ? 1 : 0;
					if (firstRange)
						adapter.NotifyItemRangeChanged(offset + 1, 1);
					if (insertBefore.HasValue)
					{
						observed.Add("Inserted");
						Assert.Equal((insertBefore == true ? 1 : 5, 1), Assert.Single(insertions.Insertions));
						if (insertBefore == true)
							offset++;
					}
					if (lastRange)
						adapter.NotifyItemRangeChanged(offset + 2, 2);

					groups.RemoveAt(insertBefore == true ? 1 : 0);
					if (firstRange && lastRange)
						Assert.Equal((offset, 1), Assert.Single(observer.Removals));
					else
						Assert.Empty(observer.Removals);
					Assert.Equal(firstRange && lastRange ? 0 : 1, observer.ResetCount);
					Assert.Equal(insertBefore.HasValue ? 5 : 3, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(insertions);
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task UnequalNativeContentRangeDoesNotLeaveStaleGroupRemovalCount()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A", "B" };
				var second = new List<string> { "C" };
				var last = new List<string> { "D" };
				var groups = new ObservableCollection<List<string>> { first, second, last };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups, Footer = "Footer" });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					second.Add(first[1]);
					first.RemoveAt(1);
					last.Clear();
					adapter.NotifyItemRangeChanged(1, 3);
					adapter.NotifyItemRemoved(3);

					groups.RemoveAt(0);
					Assert.Equal((3, 1), Assert.Single(observer.Removals));
					Assert.Equal(1, observer.ResetCount);
					Assert.Equal(3, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task ManagedReplacementAtShiftedBoundaryDoesNotPublishNativeRangeChange()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A", "B" };
				var middle = new ObservableCollection<string> { "M" };
				var last = new List<string> { "C" };
				var groups = new ObservableCollection<IList<string>> { first, middle, last };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var changes = new ChangeObserver();
				using var removals = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(changes);
				adapter.RegisterAdapterDataObserver(removals);
				try
				{
					last.Insert(0, first[1]);
					first.RemoveAt(1);
					middle[0] = "Replacement";

					Assert.Equal((2, 1), Assert.Single(changes.Changes));
					groups.RemoveAt(1);

					Assert.Equal((2, 1), Assert.Single(removals.Removals));
					Assert.Equal(0, removals.ResetCount);
					Assert.Equal(3, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(removals);
					adapter.UnregisterAdapterDataObserver(changes);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task IdenticalNestedNativeChangePublishesShiftedGroupBoundary()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A", "B" };
				var middle = new ObservableCollection<string> { "M" };
				var last = new List<string> { "C" };
				var groups = new ObservableCollection<IList<string>> { first, middle, last };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var changes = new ChangeObserver();
				using var removals = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(changes);
				adapter.RegisterAdapterDataObserver(removals);
				try
				{
					changes.AfterChange = () =>
					{
						changes.AfterChange = null;
						last.Add(first[1]);
						first.RemoveAt(1);
						adapter.NotifyItemRangeChanged(2, 1);
					};
					middle[0] = "Replacement";
					adapter.NotifyItemChanged(1);

					groups.RemoveAt(0);

					Assert.Equal((0, 1), Assert.Single(removals.Removals));
					Assert.Equal(0, removals.ResetCount);
					Assert.Equal(3, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(removals);
					adapter.UnregisterAdapterDataObserver(changes);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData("managed replacement", false)]
		[InlineData("managed replacement", true)]
		[InlineData("managed move", false)]
		[InlineData("native replacement", true)]
		[InlineData("native insertion", false)]
		[InlineData("native insertion", true)]
		[InlineData("native insertion at shifted boundary", false)]
		[InlineData("incomplete native insertion at shifted boundary", false)]
		[InlineData("overrun native insertion at shifted boundary", false)]
		[InlineData("outer addition", false)]
		[InlineData("outer addition", true)]
		[InlineData("outer addition at shifted boundary", false)]
		[InlineData("outer removal", false)]
		[InlineData("outer removal", true)]
		public async Task InterleavedChangeHandlesPendingNativeRangeChange(string change, bool before)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A", "B", "C" };
				var second = new List<string> { "D" };
				var incompleteNativeInsertion = change == "incomplete native insertion at shifted boundary";
				var overrunNativeInsertion = change == "overrun native insertion at shifted boundary";
				var invalidNativeInsertion = incompleteNativeInsertion || overrunNativeInsertion;
				var nativeInsertionAtBoundary = change == "native insertion at shifted boundary" || invalidNativeInsertion;
				var nativeInsertion = change == "native insertion" || nativeInsertionAtBoundary;
				IList<string> unrelated = change == "native replacement" || nativeInsertion
					? new List<string> { "Unrelated" }
					: new ObservableCollection<string> { "Unrelated", "Other" };
				var shiftedBoundary = change == "outer addition at shifted boundary";
				var outerAddition = shiftedBoundary || change == "outer addition";
				var outerRemoval = change == "outer removal";
				var offset = before && !outerAddition ? unrelated.Count : 0;
				var groups = new ObservableCollection<IList<string>> { first, second };
				if (!outerAddition)
					groups.Insert(nativeInsertionAtBoundary ? 1 : before ? 0 : groups.Count, unrelated);
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var removals = new RemovalObserver();
				using var changes = new ChangeObserver();
				using var insertions = new InsertionObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(removals);
				adapter.RegisterAdapterDataObserver(changes);
				adapter.RegisterAdapterDataObserver(insertions);
				try
				{
					second.AddRange(first.GetRange(1, 2));
					first.RemoveRange(1, 2);
					adapter.NotifyItemRangeChanged(offset + 1, 1);
					changes.Changes.Clear();
					if (outerAddition)
					{
						groups.Insert(shiftedBoundary ? 1 : before ? 0 : groups.Count, new List<string> { "Added group" });
						if (shiftedBoundary)
						{
							Assert.Empty(insertions.Insertions);
							Assert.Equal(1, removals.ResetCount);
						}
						else
						{
							Assert.Equal((before ? 0 : 4, 1), Assert.Single(insertions.Insertions));
						}
						offset = before ? 1 : 0;
					}
					else if (outerRemoval)
					{
						groups.RemoveAt(before ? 0 : groups.Count - 1);
						Assert.Equal((before ? 0 : 4, unrelated.Count), Assert.Single(removals.Removals));
						removals.Removals.Clear();
						offset = 0;
					}
					else if (change == "managed move")
					{
						((ObservableCollection<string>)unrelated).Move(0, 1);
					}
					else if (nativeInsertion)
					{
						unrelated.Add("Inserted");
						var position = nativeInsertionAtBoundary ? 2 : before ? 1 : 5;
						adapter.NotifyItemInserted(position);
						Assert.Equal((position, 1), Assert.Single(insertions.Insertions));
						if (before)
							offset++;
					}
					else
					{
						unrelated[0] = "Replacement";
						if (change == "native replacement")
							adapter.NotifyItemChanged(before ? 0 : 4);
						Assert.Equal((before ? 0 : 4, 1), Assert.Single(changes.Changes));
					}
					if (nativeInsertionAtBoundary)
						adapter.NotifyItemRangeChanged(3, incompleteNativeInsertion ? 1 : overrunNativeInsertion ? 4 : 3);
					else if (!shiftedBoundary)
						adapter.NotifyItemRangeChanged(offset + 2, 2);

					var previousCount = adapter.ItemCount;
					groups.RemoveAt(before && !outerRemoval ? 1 : 0);
					if (invalidNativeInsertion)
						Assert.Empty(removals.Removals);
					else
						Assert.Equal((offset, 1), Assert.Single(removals.Removals));
					Assert.Equal(previousCount - 1, adapter.ItemCount);
					Assert.Equal(shiftedBoundary || invalidNativeInsertion ? 1 : 0, removals.ResetCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(insertions);
					adapter.UnregisterAdapterDataObserver(changes);
					adapter.UnregisterAdapterDataObserver(removals);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task RemovingGroupAfterOverlappingReorderRequiresCompleteCoverage(bool completeCoverage)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A", "B", "C" };
				var second = new List<string> { "D", "E" };
				var groups = new ObservableCollection<List<string>> { first, second };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups, CanReorderItems = true };
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var adapter = handler.PlatformView.GetAdapter();
				using var observer = new RemovalObserver();
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					second.AddRange(first.GetRange(1, 2));
					first.RemoveRange(1, 2);
					adapter.NotifyItemChanged(1);
					Assert.True(Assert.IsAssignableFrom<IItemTouchHelperAdapter>(adapter).OnItemMove(1, 2));
					if (completeCoverage)
						adapter.NotifyItemChanged(1);
					adapter.NotifyItemRangeChanged(3, 2);

					var count = adapter.ItemCount;
					groups.RemoveAt(0);
					if (completeCoverage)
						Assert.Equal((0, 1), Assert.Single(observer.Removals));
					else
						Assert.Empty(observer.Removals);
					Assert.Equal(completeCoverage ? 0 : 1, observer.ResetCount);
					Assert.Equal(count - 1, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					collectionView.Handler = null;
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task RemovingGroupAfterReorderOverflowsCoverageRequiresCompleteRefresh(bool completeCoverage)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = Enumerable.Range(0, 131).ToList();
				var second = new List<int> { 131 };
				var groups = new ObservableCollection<List<int>> { first, second };
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups, CanReorderItems = true };
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var adapter = handler.PlatformView.GetAdapter();
				using var observer = new RemovalObserver();
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					second.AddRange(first.GetRange(1, 130));
					first.RemoveRange(1, 130);
					adapter.NotifyItemRangeChanged(1, 3);
					for (var position = 5; position <= 129; position += 2)
						adapter.NotifyItemChanged(position);

					Assert.True(Assert.IsAssignableFrom<IItemTouchHelperAdapter>(adapter).OnItemMove(131, 2));
					adapter.NotifyItemRangeChanged(0, completeCoverage ? 132 : 131);
					groups.RemoveAt(0);

					if (completeCoverage)
						Assert.Equal((0, 1), Assert.Single(observer.Removals));
					else
						Assert.Empty(observer.Removals);
					Assert.Equal(completeCoverage ? 0 : 1, observer.ResetCount);
					Assert.Equal(131, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					collectionView.Handler = null;
				}
			});
		}

		[Theory]
		[InlineData(0, true)]
		[InlineData(1, true)]
		[InlineData(1, false)]
		public async Task GroupRemovalAfterManagedInsertInsideNativeRange(int insertIndex, bool completeCoverage)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var prefix = new ObservableCollection<string> { "M" };
				var first = new List<string> { "A", "B", "C" };
				var second = new List<string> { "D" };
				var groups = new ObservableCollection<IList<string>> { prefix, first, second };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					second.AddRange(first.GetRange(1, 2));
					first.RemoveRange(1, 2);
					adapter.NotifyItemRangeChanged(0, 3);
					prefix.Insert(insertIndex, "N");
					if (completeCoverage)
						adapter.NotifyItemRangeChanged(4, 2);

					groups.RemoveAt(1);
					if (completeCoverage)
						Assert.Equal((2, 1), Assert.Single(observer.Removals));
					else
						Assert.Empty(observer.Removals);
					Assert.Equal(completeCoverage ? 0 : 1, observer.ResetCount);
					Assert.Equal(5, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task RemovingGroupAtDisputedStartResetsRatherThanPublishingInvalidRange()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A", "B", "C" };
				var second = new List<string> { "D" };
				var groups = new ObservableCollection<List<string>> { first, second, new() { "E" } };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					second.AddRange(first.GetRange(1, 2));
					first.RemoveRange(1, 2);
					adapter.NotifyItemChanged(1);

					groups.RemoveAt(1);
					Assert.Empty(observer.Removals);
					Assert.Equal(1, observer.ResetCount);
					Assert.Equal(2, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task ChildChangeDoesNotUseGroupStartDisputedByPendingRange()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A", "B", "C" };
				var middle = new ObservableCollection<string> { "M" };
				var last = new List<string> { "D" };
				var groups = new ObservableCollection<IList<string>> { first, middle, last };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var removals = new RemovalObserver();
				using var insertions = new InsertionObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(removals);
				adapter.RegisterAdapterDataObserver(insertions);
				try
				{
					last.AddRange(first.GetRange(1, 2));
					first.RemoveRange(1, 2);
					adapter.NotifyItemRangeChanged(1, 1);

					middle.Add("N");
					Assert.Empty(insertions.Insertions);
					Assert.Equal(1, removals.ResetCount);

					adapter.NotifyItemRangeChanged(3, 3);
					groups.RemoveAt(0);
					Assert.Equal((0, 1), Assert.Single(removals.Removals));
					Assert.Equal(5, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(insertions);
					adapter.UnregisterAdapterDataObserver(removals);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		public async Task OutOfOrderNativeRangeChangesReconcileGroupCountsOnlyWhenGapIsCovered(bool interleaveBoundaries, bool fillGap)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A", "B", "C", "D" };
				var second = new List<string> { "E" };
				var third = new List<string> { "F", "G", "H", "I" };
				var fourth = new List<string> { "J" };
				var groups = new ObservableCollection<IList<string>> { first, second };
				if (interleaveBoundaries)
				{
					groups.Add(third);
					groups.Add(fourth);
				}
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					second.AddRange(first.GetRange(1, 3));
					first.RemoveRange(1, 3);
					adapter.NotifyItemRangeChanged(1, 1);
					if (interleaveBoundaries)
					{
						fourth.AddRange(third.GetRange(1, 3));
						third.RemoveRange(1, 3);
						adapter.NotifyItemRangeChanged(6, 1);
					}
					adapter.NotifyItemRangeChanged(3, 2);
					if (fillGap)
						adapter.NotifyItemRangeChanged(2, 1);

					if (interleaveBoundaries)
					{
						adapter.NotifyItemRangeChanged(7, 3);
						groups.RemoveAt(2);
						Assert.Equal((5, 1), Assert.Single(observer.Removals));
						observer.Removals.Clear();
					}
					groups.RemoveAt(0);
					if (fillGap)
						Assert.Equal((0, 1), Assert.Single(observer.Removals));
					else
						Assert.Empty(observer.Removals);
					Assert.Equal(fillGap ? 0 : 1, observer.ResetCount);
					Assert.Equal(interleaveBoundaries ? 8 : 4, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(9_999, 4_999, 14)]
		[InlineData(10_000, 4_999, 14)]
		[InlineData(10_001, 5_000, 1)]
		public void NativeChangeLookupDoesNotScanDisjointPrefix(int position, int firstTouchingRange, int maxReads)
		{
			var ranges = new IndexReadCountingNativeRanges(
				Enumerable.Range(0, 5_000).Select(index => (index * 2 + 1, index * 2 + 2L)).ToArray());

			Assert.Equal(firstTouchingRange, ObservableGroupedSource.FindFirstTouchingNativeRange(ranges, position));
			Assert.InRange(ranges.IndexReads, 1, maxReads);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SequentialNativeChangesDoNotRescanPublishedGroupPrefix(bool descending)
		{
			const int groupCount = 10_000;
			var counts = new IndexReadCountingGroupCounts(Enumerable.Repeat(1, groupCount).ToArray());
			(int Group, int Offset) cursor = default;
			for (int i = 0; i < groupCount; i++)
			{
				var position = descending ? groupCount - 1 - i : i;
				cursor = ObservableGroupedSource.FindNativeRangeGroup(counts, position, cursor);
				var expected = System.Math.Max(0, position - 1);
				Assert.Equal((expected, expected), cursor);
			}

			Assert.InRange(counts.IndexReads, groupCount, 2 * groupCount);
			Assert.Equal((2, 2), ObservableGroupedSource.FindNativeRangeGroup(counts, 3, cursor));
		}

		[Fact]
		public void AlternatingNativeChangesDoNotRescanPublishedGroupPrefix()
		{
			const int groupCount = 10_000;
			var counts = new IndexReadCountingGroupCounts(Enumerable.Repeat(1, groupCount).ToArray());
			ObservableGroupedSource.NativeGroupCountIndex groupEnds = null;
			(int Group, int Offset) cursor = default;
			for (int i = 0; i < groupCount / 2; i++)
			{
				cursor = ObservableGroupedSource.FindNativeChangeGroup(counts, i, cursor, ref groupEnds);
				var expected = System.Math.Max(0, i - 1);
				Assert.Equal((expected, expected), cursor);
				var end = groupCount - 2 - i;
				cursor = ObservableGroupedSource.FindNativeChangeGroup(counts, end + 1, cursor, ref groupEnds);
				Assert.Equal((end, end), cursor);
			}

			Assert.InRange(counts.IndexReads, 1, groupCount + 33);
		}

		[Fact]
		public async Task NativeChangeLookupUsesNewBoundariesAfterStructuralNotifications()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var groups = new ObservableCollection<List<string>>(
					Enumerable.Range(0, 40).Select(static _ => new List<string> { "row" }));
				using var source = new ObservableGroupedSource(
					new CollectionView { IsGrouped = true, ItemsSource = groups }, new MockCollectionChangedNotifier());

				source.ReconcileNativeGroupChange(39, 1);
				Assert.Equal((38, 38), source.NativeRangeLookup);

				groups[0].Insert(0, "new");
				source.ReconcileNativeGroupCount(0, 1);
				source.ReconcileNativeGroupChange(39, 1);
				Assert.Equal((37, 38), source.NativeRangeLookup);

				groups.RemoveAt(0);
				source.ReconcileNativeGroupChange(38, 1);
				Assert.Equal((37, 37), source.NativeRangeLookup);
			});
		}

		[Fact]
		public void ReverseNativeRemovalsKeepThePublishedLookupPrefix()
		{
			const int groupCount = 10_000;
			var groups = Enumerable.Range(0, groupCount)
				.Select(static _ => new List<string> { "Kept", "Removed" })
				.ToList();
			using var source = new ObservableGroupedSource(
				new CollectionView { IsGrouped = true, ItemsSource = groups },
				new MockCollectionChangedNotifier());
			for (int group = groupCount - 1; group >= 0; group--)
			{
				groups[group].RemoveAt(1);
				source.ReconcileNativeGroupCount(group * 2 + 1, -1);
				Assert.Equal((group, group * 2), source.NativeRangeLookup);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void NativeInsertionLookupReadsLinearNumberOfPublishedGroups(bool alternate)
		{
			const int groupCount = 10_000;
			var counts = new IndexReadCountingGroupCounts(Enumerable.Repeat(2, groupCount).ToList());
			(int Group, int Offset) cursor = default;
			ObservableGroupedSource.NativeGroupCountIndex groupEnds = null;
			for (int n = 0; n < groupCount; n++)
			{
				var group = alternate ? n % 2 == 0 ? n / 2 : groupCount - 1 - n / 2 : n;
				var offset = 2 * group + (alternate ? (n + 1) / 2 : n);
				cursor = ObservableGroupedSource.FindNativeChangeGroup(counts, offset + 1, cursor, ref groupEnds);
				Assert.Equal((group, offset), cursor);
				counts[cursor.Group]++;
				groupEnds?.Add(group, 1);
			}

			Assert.InRange(counts.IndexReads, groupCount, 2 * groupCount);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task SequentialNativeWithinGroupMovesDeferUnrelatedCountChecks(bool unpublishedChange, bool alternate)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const int groupCount = 256;
				var groups = new ObservableCollection<CountReadGroup>(
					Enumerable.Range(0, groupCount).Select(static _ => new CountReadGroup { "first", "second" }));
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(
					new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);
				for (int n = 0; n < groupCount; n++)
					groups[n].CountReads = 0;
				if (unpublishedChange)
					groups[^1].Add("unpublished");

				for (int i = 0; i < groupCount - 1; i++)
				{
					var n = !alternate ? i : i % 2 == 0 ? i / 2 : groupCount - 2 - i / 2;
					var group = groups[n];
					(group[0], group[1]) = (group[1], group[0]);
					source.ReconcileNativeGroupMove(2 * n, 2 * n + 1, 1);
					Assert.Equal((n, 2 * n), source.NativeRangeLookup);
				}
				Assert.InRange(groups.Sum(static group => group.CountReads), 1, 2 * groupCount);
				groups.RemoveAt(0);
				Assert.Equal(unpublishedChange ? ("Reset", -1, 0) : ("Remove", 0, 2), Assert.Single(notifier.Changes));
			});
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, false)]
		[InlineData(true, true)]
		[InlineData(false, true)]
		public async Task NativeCrossGroupMovesKeepThePublishedLookupPrefix(bool forward, bool alternate)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const int pairCount = 256;
				var groups = new ObservableCollection<List<string>>(Enumerable.Range(0, pairCount * 2)
					.Select(static _ => new List<string> { "first", "second" }));
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				var source = Assert.IsType<ObservableGroupedSource>(adapter.ItemsSource);
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					ObservableGroupedSource.NativeGroupCountIndex groupEnds = null;
					for (int n = 0; n < pairCount; n++)
					{
						var pair = !alternate ? (forward ? n : pairCount - n - 1)
							: n % 2 == 0 ? n / 2 : pairCount - n / 2 - 1;
						var firstGroup = 2 * pair;
						var firstRow = 4 * pair;
						var from = groups[firstGroup + (forward ? 0 : 1)];
						var to = groups[firstGroup + (forward ? 1 : 0)];
						var index = forward ? 1 : 0;
						to.Insert(1, from[index]);
						from.RemoveAt(index);
						adapter.NotifyItemMoved(firstRow + (forward ? 1 : 2), firstRow + (forward ? 2 : 1));
						Assert.Equal((firstGroup, firstRow), source.NativeRangeLookup);
						if (alternate && n == 1)
							groupEnds = Assert.IsType<ObservableGroupedSource.NativeGroupCountIndex>(source.NativeChangeGroupEnds);
						else if (alternate && n > 1)
							Assert.Same(groupEnds, source.NativeChangeGroupEnds);
						if (groupEnds != null)
						{
							Assert.Equal(forward ? (firstGroup + 1, firstRow + 1) : (firstGroup, firstRow),
								groupEnds.Find(firstRow + (forward ? 2 : 3)));
						}
					}

					groups.RemoveAt(0);
					Assert.Equal((0, forward ? 1 : 3), Assert.Single(observer.Removals));
					Assert.Equal(0, observer.ResetCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task MixedNativeReplacementBatchesReuseThePublishedPrefix()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const int groupCount = 128;
				var groups = new ObservableCollection<List<string>>(Enumerable.Range(0, groupCount)
					.Select(static _ => new List<string> { "First", "Last" }));
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);
				for (int n = 0; n < groupCount; n++)
				{
					groups[n].RemoveAt(1);
					groups[n].Add("Replacement");
					source.ReconcileNativeGroupCount(2 * n + 1, -1);
					source.ReconcileNativeGroupCount(2 * n + 1, 1);

					Assert.Equal((n, 2 * n), source.NativeRangeLookup);
				}

				Assert.Null(source.NativeChangeGroupEnds);
				groups.RemoveAt(groupCount - 1);
				Assert.Equal(("Remove", 2 * (groupCount - 1), 2), Assert.Single(notifier.Changes));
			});
		}

		sealed class CountReadGroup : Collection<string>, IList
		{
			public int CountReads { get; set; }

			int ICollection.Count
			{
				get
				{
					CountReads++;
					return Count;
				}
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task IndependentNativeTransitPairsOnlyReadAffectedGroupCounts(bool ambiguous)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const int triples = 128;
				var groups = new ObservableCollection<CountReadGroup>(Enumerable.Range(0, triples * 3)
					.Select(n => !ambiguous ? new CountReadGroup { "first", "second" }
						: n % 3 == 0 ? new CountReadGroup { "first", "second", "third" } : new CountReadGroup { "first" }));
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);
				foreach (var group in groups)
					group.CountReads = 0;

				for (int n = 0; n < triples; n++)
				{
					var first = groups[3 * n];
					if (ambiguous)
					{
						groups[3 * n + 1].Add(first[1]);
						groups[3 * n + 2].Insert(0, first[2]);
						first.RemoveAt(2);
						first.RemoveAt(1);
						source.ReconcileNativeGroupMove(5 * n + 1, 5 * n + 3, 1);
						source.ReconcileNativeGroupMove(5 * n + 1, 5 * n + 3, 1);
					}
					else
					{
						groups[3 * n + 2].Insert(1, first[1]);
						first.RemoveAt(1);
						source.ReconcileNativeGroupMove(6 * n + 1, 6 * n + 2, 1);
						source.ReconcileNativeGroupMove(6 * n + 2, 6 * n + 4, 1);
					}
				}

				Assert.InRange(groups.Sum(static group => group.CountReads), 1, triples * 24);
				groups.RemoveAt(0);
				Assert.Equal(("Remove", 0, 1), Assert.Single(notifier.Changes));
			});
		}

		[Fact]
		public async Task NativeTransitMovesKeepThePublishedLookupPrefix()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const int groupCount = 256;
				var groups = new ObservableCollection<CountReadGroup>(Enumerable.Range(0, groupCount)
					.Select(static _ => new CountReadGroup { "first", "second" }));
				var notifier = new MockCollectionChangedNotifier();
				using var source = new ObservableGroupedSource(new CollectionView { IsGrouped = true, ItemsSource = groups }, notifier);
				var carried = groups[0][1];
				groups[0].RemoveAt(1);
				groups[^1].Insert(1, carried);
				foreach (var group in groups)
					group.CountReads = 0;

				for (int n = 1; n < groupCount; n++)
				{
					source.ReconcileNativeGroupMove(n == 1 ? 1 : 2 * (n - 1), 2 * n, 1);
					if (n < groupCount - 1)
						Assert.Equal(n - 1, source.NativeRangeLookup.Group);
				}

				Assert.InRange(groups.Sum(static group => group.CountReads), 1, groupCount * 12);
				groups.RemoveAt(groupCount - 1);
				Assert.Equal(("Remove", 2 * groupCount - 3, 3), Assert.Single(notifier.Changes));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeAdapterInsertionsKeepThePublishedLookupPrefix(bool alternate)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const int groupCount = 10_000;
				var groups = Enumerable.Range(0, groupCount)
					.Select(static _ => new List<string> { "First", "Last" })
					.ToList();
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				var source = Assert.IsType<ObservableGroupedSource>(adapter.ItemsSource);
				recyclerView.SetAdapter(adapter);
				try
				{
					for (int n = 0; n < groupCount; n++)
					{
						var group = alternate ? n % 2 == 0 ? n / 2 : groupCount - 1 - n / 2 : n;
						var offset = 2 * group + (alternate ? (n + 1) / 2 : n);
						groups[group].Insert(1, "Inserted");
						adapter.NotifyItemInserted(offset + 1);
						Assert.Equal((group, offset), source.NativeRangeLookup);
					}
				}
				finally
				{
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(0)]
		[InlineData(128)]
		public async Task ManagedChildCountChangesKeepTheNativeLookupIndex(int managedGroupIndex)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const int groupCount = 256;
				var managedGroup = new ObservableCollection<string> { "First", "Last" };
				var groups = Enumerable.Range(0, groupCount)
					.Select(static _ => (IList<string>)new List<string> { "First", "Last" })
					.ToList();
				groups[managedGroupIndex] = managedGroup;
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				var source = Assert.IsType<ObservableGroupedSource>(adapter.ItemsSource);
				recyclerView.SetAdapter(adapter);
				try
				{
					const int lastGroupOffset = 2 * (groupCount - 1);
					groups[^1][1] = "Changed";
					adapter.NotifyItemChanged(lastGroupOffset + 1);
					var index = Assert.IsType<ObservableGroupedSource.NativeGroupCountIndex>(source.NativeChangeGroupEnds);
					Assert.Equal((groupCount - 1, lastGroupOffset), source.NativeRangeLookup);

					for (int n = 0; n < 8; n++)
					{
						if (n % 2 == 0)
							managedGroup.Add("Inserted");
						else
							managedGroup.RemoveAt(2);

						var expectedOffset = lastGroupOffset + managedGroup.Count - 2;
						groups[^1][1] = n.ToString();
						adapter.NotifyItemChanged(expectedOffset + 1);

						Assert.Same(index, source.NativeChangeGroupEnds);
						Assert.Equal((groupCount - 1, expectedOffset), source.NativeRangeLookup);
					}
				}
				finally
				{
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task DistantNativeRangeRedistributionsKeepTheUpdatedGroupIndex()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				const int pairCount = 128;
				var groups = Enumerable.Range(0, pairCount * 2)
					.Select(static _ => new List<string> { "First", "Last" }).ToList();
				using var source = new ObservableGroupedSource(new CollectionView { IsGrouped = true, ItemsSource = groups },
					new MockCollectionChangedNotifier());
				source.ReconcileNativeGroupChange(4 * pairCount - 1, 1);
				var index = Assert.IsType<ObservableGroupedSource.NativeGroupCountIndex>(source.NativeChangeGroupEnds);

				for (int n = 0; n < pairCount; n++)
				{
					var pair = n % 2 == 0 ? n / 2 : pairCount - 1 - n / 2;
					var firstGroup = 2 * pair;
					groups[firstGroup + 1].Add(groups[firstGroup][1]);
					groups[firstGroup].RemoveAt(1);
					source.ReconcileNativeGroupChange(4 * pair + 1, 3);

					Assert.Same(index, source.NativeChangeGroupEnds);
					Assert.Equal((firstGroup + 1, 4 * pair + 1), index.Find(4 * pair + 2));
				}
			});
		}

		[Fact]
		public void BackwardNativeChangeLookupKeepsFirstGroupEndingAtBoundary()
		{
			int[] counts = [2, 0, 0, 3, 1];
			Assert.Equal((0, 0), ObservableGroupedSource.FindNativeRangeGroup(counts, 2, (4, 5)));
			Assert.Equal((3, 2), ObservableGroupedSource.FindNativeRangeGroup(counts, 3, (4, 5)));
		}

		sealed class IndexReadCountingGroupCounts(IList<int> groupCounts) : Collection<int>(groupCounts), IReadOnlyList<int>
		{
			public int IndexReads { get; private set; }

			int IReadOnlyList<int>.this[int index]
			{
				get
				{
					IndexReads++;
					return this[index];
				}
			}
		}

		[Fact]
		public void RepeatedLegacyReplacementRangesDoNotScanUntouchedPublishedSuffix()
		{
			const int replacements = 128;
			var counts = new IndexReadCountingGroupCounts(
				Enumerable.Repeat(2, 10_000).Prepend(1).ToArray());

			for (int n = 0; n < replacements; n++)
				Assert.True(ObservableGroupedSource.HasAtLeastPublishedRows(counts, 4, false, false));

			Assert.InRange(counts.IndexReads, 1, replacements * 3);
		}

		[Theory]
		[InlineData(0, false, false)]
		[InlineData(198, false, false)]
		[InlineData(200, false, false)]
		[InlineData(198, true, false)]
		[InlineData(200, true, false)]
		[InlineData(198, false, true)]
		[InlineData(200, false, true)]
		public async Task FragmentedNativeChangesRecoverGroupCountsOnlyAfterCompleteCoverage(int lastEvenPosition, bool disjointMove, bool disjointInsertion)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = Enumerable.Repeat("First", 201).ToList();
				var second = new List<string> { "Second" };
				var groups = new ObservableCollection<List<string>> { first, second };
				var third = new List<string> { "Third 0", "Third 1" };
				if (disjointMove || disjointInsertion)
					groups.Add(third);
				var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(collectionView);
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					second.AddRange(first.GetRange(1, 200));
					first.RemoveRange(1, 200);
					for (var position = 199; position > 0; position -= 2)
						adapter.NotifyItemChanged(position);
					if (disjointMove)
					{
						third.Reverse();
						adapter.NotifyItemMoved(202, 203);
					}
					if (disjointInsertion)
					{
						third.Add("Third 2");
						adapter.NotifyItemInserted(204);
					}
					if (lastEvenPosition > 0)
					{
						for (var position = 2; position <= lastEvenPosition; position += 2)
							adapter.NotifyItemChanged(position);
						adapter.NotifyItemChanged(201);
					}

					var completeCoverage = lastEvenPosition == 200;
					groups.RemoveAt(0);
					if (completeCoverage)
						Assert.Equal((0, 1), Assert.Single(observer.Removals));
					else
						Assert.Empty(observer.Removals);
					Assert.Equal(completeCoverage ? 0 : 1, observer.ResetCount);
					Assert.Equal(disjointInsertion ? 204 : disjointMove ? 203 : 201, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Theory]
		[InlineData(0, 131, false)]
		[InlineData(0, 132, false)]
		[InlineData(0, 132, true)]
		[InlineData(1, 131, false)]
		[InlineData(2, 130, false)]
		[InlineData(4, 128, false)]
		public async Task FullNativeChangeAfterOverlappingMoveRecoversDiscardedCoverage(int start, int changedRows, bool silentlyGrow)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = Enumerable.Range(0, 131).ToList();
				var second = new List<int> { 131 };
				var groups = new ObservableCollection<List<int>> { first, second };
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					second.AddRange(first.GetRange(1, 130));
					first.RemoveRange(1, 130);
					for (var position = 1; position < 130; position += 2)
						adapter.NotifyItemChanged(position);
					(second[1], second[2]) = (second[2], second[1]);
					adapter.NotifyItemMoved(2, 3);
					if (silentlyGrow)
						second.Add(132);
					adapter.NotifyItemRangeChanged(start, changedRows);

					groups.RemoveAt(0);

					if (start <= 1 && start + changedRows == 132 && !silentlyGrow)
					{
						Assert.Equal((0, 1), Assert.Single(observer.Removals));
						Assert.Equal(0, observer.ResetCount);
					}
					else
					{
						Assert.Empty(observer.Removals);
						Assert.Equal(1, observer.ResetCount);
					}
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		sealed class IndexReadCountingNativeRanges(IList<(int Start, long End)> ranges)
			: Collection<(int Start, long End)>(ranges), IReadOnlyList<(int Start, long End)>
		{
			public int IndexReads { get; private set; }

			(int Start, long End) IReadOnlyList<(int Start, long End)>.this[int index]
			{
				get
				{
					IndexReads++;
					return this[index];
				}
			}
		}

		[Theory]
		[InlineData(false, "forward")]
		[InlineData(true, "forward")]
		[InlineData(false, "backward")]
		[InlineData(false, "empty destination")]
		[InlineData(false, "unpublished growth")]
		[InlineData(false, "unrelated growth")]
		[InlineData(false, "outer header")]
		[InlineData(false, "header only")]
		public async Task RangeChangePublishesOnlyEqualTotalGroupCounts(bool payload, string scenario)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var first = new List<string> { "A", "B" };
				var second = scenario == "empty destination" ? new List<string>() : new List<string> { "C" };
				var groups = new ObservableCollection<List<string>> { first, second };
				var unrelated = new List<string> { "D" };
				if (scenario == "unrelated growth")
					groups.Add(unrelated);
				var hasHeader = scenario is "outer header" or "header only";
				using var recyclerView = new RecyclerView(MauiContext.Context);
				using var adapter = new StableIdGroupedAdapter(new CollectionView { IsGrouped = true, ItemsSource = groups, Header = hasHeader ? "Header" : null });
				using var observer = new RemovalObserver();
				recyclerView.SetAdapter(adapter);
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					if (scenario == "backward")
					{
						first.Add(second[0]);
						second.RemoveAt(0);
					}
					else if (scenario == "unpublished growth")
					{
						first.Add("Unpublished");
					}
					else
					{
						second.Add(first[1]);
						first.RemoveAt(1);
						if (scenario == "unrelated growth")
							unrelated.Add("Unpublished");
					}

					var position = hasHeader ? 0 : scenario == "backward" ? 2 : 1;
					var count = scenario switch
					{
						"outer header" => adapter.ItemCount,
						"header only" or "backward" or "empty destination" => 1,
						_ => 2
					};
					if (payload)
					{
						using var value = new Java.Lang.String("Payload");
						adapter.NotifyItemRangeChanged(position, count, value);
					}
					else
						adapter.NotifyItemRangeChanged(position, count);

					groups.RemoveAt(0);
					if (scenario == "unpublished growth")
					{
						Assert.Empty(observer.Removals);
						Assert.Equal(1, observer.ResetCount);
						Assert.Equal(1, adapter.ItemCount);
						return;
					}
					var expectedRemoved = scenario == "backward" ? 3 : scenario == "header only" ? 2 : 1;
					Assert.Equal((hasHeader ? 1 : 0, expectedRemoved), Assert.Single(observer.Removals));
					if (scenario == "unrelated growth")
					{
						groups.Remove(unrelated);
						Assert.Equal((2, 1), observer.Removals[1]);
					}
					Assert.Equal(0, observer.ResetCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					recyclerView.SetAdapter(null);
				}
			});
		}

		[Fact]
		public async Task RemovingAliasedGroupAfterReorderUsesUnchangedCount()
		{
			SetupBuilder();

			var shared = new List<string> { "First", "Second" };
			var groups = new ObservableCollection<List<string>> { shared, shared };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				CanReorderItems = true,
				CanMixGroups = true,
				GroupHeaderTemplate = new DataTemplate(() => new Label())
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var adapter = handler.PlatformView.GetAdapter();
				using var observer = new RemovalObserver();
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					Assert.True(Assert.IsAssignableFrom<IItemTouchHelperAdapter>(adapter).OnItemMove(2, 4));
					Assert.Equal(new[] { "First", "Second" }, shared);

					groups.RemoveAt(0);
					Assert.Equal((0, 3), Assert.Single(observer.Removals));
					Assert.Equal(3, adapter.ItemCount);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					collectionView.Handler = null;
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

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task WrappedButtonFitsGridWithMaximumWidthAndMargin(bool useCachedSize)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var collectionHandler = CreateHandler<CollectionViewHandler>(new CollectionView());
				var context = collectionHandler.PlatformView.Context;
				var button = new Button
				{
					LineBreakMode = LineBreakMode.WordWrap,
					Text = "The wrapped button should have enough height for every line of text. " +
						"The root grid's maximum width and horizontal margins both limit the available width."
				};
				var grid = new Grid
				{
					MaximumWidthRequest = 300,
					Margin = new Thickness(50, 0),
					Children = { button }
				};
				using var itemView = new ItemContentView(context);
				try
				{
					itemView.RealizeContent(grid, collectionHandler.VirtualView);
					var platformButton = Assert.IsAssignableFrom<IButtonHandler>(button.Handler).PlatformView;
					platformButton.SetMaxWidth((int)context.ToPixels(150));

					int itemWidth = (int)context.ToPixels(600);
					if (useCachedSize)
					{
						itemView.HandleItemSizingStrategy(null, new Size(itemWidth, context.ToPixels(600)));
					}

					itemView.Measure(
						AView.MeasureSpec.MakeMeasureSpec(itemWidth, global::Android.Views.MeasureSpecMode.Exactly),
						AView.MeasureSpec.MakeMeasureSpec(0, global::Android.Views.MeasureSpecMode.Unspecified));
					itemView.Layout(0, 0, itemWidth, itemView.MeasuredHeight);

					// MaximumWidthRequest caps the content; the margins sit outside that cap (#42316).
					int expectedButtonWidth = (int)context.ToPixels(System.Math.Min(600 - grid.Margin.HorizontalThickness, grid.MaximumWidthRequest));
					Assert.InRange(platformButton.Width, expectedButtonWidth - 1, expectedButtonWidth + 1);
					Assert.NotNull(platformButton.Layout);
					Assert.True(platformButton.LineCount > 1);
					int textHeight = System.Math.Max(platformButton.MinimumHeight,
						platformButton.Layout.Height + platformButton.CompoundPaddingTop + platformButton.CompoundPaddingBottom);
					double desiredHeight = context.ToPixels(button.DesiredSize.Height);
					Assert.InRange(desiredHeight, textHeight - 1d, textHeight + 1d);
					if (!useCachedSize)
					{
						Assert.InRange(platformButton.Height, textHeight - 1, textHeight + 1);
					}
				}
				finally
				{
					itemView.Recycle();
					((IElementHandler)collectionHandler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(ItemSizingStrategy.MeasureAllItems, double.PositiveInfinity)]
		[InlineData(ItemSizingStrategy.MeasureFirstItem, double.PositiveInfinity)]
		[InlineData(ItemSizingStrategy.MeasureAllItems, 350)]
		[InlineData(ItemSizingStrategy.MeasureFirstItem, 350)]
		public async Task WrappedButtonItemResizesWithCollectionView(ItemSizingStrategy sizingStrategy, double maximumWidth)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				CollectionView CreateCollectionView() => new CollectionView
				{
					ItemSizingStrategy = sizingStrategy,
					SelectionMode = SelectionMode.None,
					ItemsSource = new[] { "First", "Second", "Third", "Fourth" },
					ItemTemplate = new DataTemplate(() =>
					{
						var grid = new Grid
						{
							ColumnDefinitions =
							{
								new ColumnDefinition(GridLength.Auto),
								new ColumnDefinition(GridLength.Auto),
								new ColumnDefinition(GridLength.Auto),
								new ColumnDefinition(GridLength.Star),
								new ColumnDefinition(GridLength.Auto),
								new ColumnDefinition(GridLength.Auto),
								new ColumnDefinition(GridLength.Auto)
							}
						};

						for (int column = 0; column < 7; column++)
						{
							View child = column == 3
								? new Button
								{
									LineBreakMode = LineBreakMode.WordWrap,
									MaximumWidthRequest = maximumWidth,
									Text = "A long button text that must wrap onto multiple lines. " +
										"Changing the available width must recalculate the item height " +
										"without leaving the space from the previous layout."
								}
								: new Label { Text = $"C{column + 1}" };
							Grid.SetColumn(child, column);
							grid.Children.Add(child);
						}

						return grid;
					})
				};

				int MeasureAndLayout(RecyclerView recyclerView, int width, int height)
				{
					int pixelWidth = (int)recyclerView.Context.ToPixels(width);
					int pixelHeight = (int)recyclerView.Context.ToPixels(height);
					recyclerView.Measure(
						AView.MeasureSpec.MakeMeasureSpec(pixelWidth, global::Android.Views.MeasureSpecMode.Exactly),
						AView.MeasureSpec.MakeMeasureSpec(pixelHeight, global::Android.Views.MeasureSpecMode.Exactly));
					recyclerView.Layout(0, 0, pixelWidth, pixelHeight);

					var holder = Assert.IsType<TemplatedItemViewHolder>(recyclerView.FindViewHolderForAdapterPosition(0));
					var grid = Assert.IsType<Grid>(holder.View);
					var button = Assert.IsType<Button>(grid.Children[3]);
					var platformButton = Assert.IsAssignableFrom<IButtonHandler>(button.Handler).PlatformView;
					Assert.NotNull(platformButton.Layout);

					int contentHeight = System.Math.Max(platformButton.MinimumHeight,
						platformButton.Layout.Height + platformButton.CompoundPaddingTop + platformButton.CompoundPaddingBottom);
					Assert.InRange(platformButton.Height, contentHeight - 1, contentHeight + 1);
					Assert.InRange(holder.ItemView.Height, contentHeight - 1, contentHeight + 1);
					if (!double.IsPositiveInfinity(maximumWidth))
					{
						Assert.True(platformButton.Context.FromPixels(platformButton.Width) <= maximumWidth + 1);
					}

					return holder.ItemView.Height;
				}

				var collectionView = CreateCollectionView();
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				int portraitHeight = MeasureAndLayout(handler.PlatformView, 300, 600);
				Assert.True(portraitHeight > 0);

				for (int iteration = 0; iteration < 2; iteration++)
				{
					int landscapeHeight = MeasureAndLayout(handler.PlatformView, 600, 300);
					Assert.True(landscapeHeight < portraitHeight, "Wider items should need less height for wrapped text.");

					Assert.Equal(portraitHeight, MeasureAndLayout(handler.PlatformView, 300, 600));
				}

				((IElementHandler)handler).DisconnectHandler();
			});
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, false)]
		[InlineData(true, true)]
		[InlineData(false, true)]
		public async Task RemovingHeaderOrFooterRestoresEmptyViewHeight(bool isHeader, bool useTemplate)
		{
			SetupBuilder();

			var initialEmptyView = new Grid();
			var collectionView = new CollectionView
			{
				EmptyView = initialEmptyView,
				HeightRequest = 400,
				WidthRequest = 400
			};
			var property = useTemplate
				? (isHeader ? StructuredItemsView.HeaderTemplateProperty : StructuredItemsView.FooterTemplateProperty)
				: (isHeader ? StructuredItemsView.HeaderProperty : StructuredItemsView.FooterProperty);
			object content = useTemplate
				? new DataTemplate(() => new Grid { HeightRequest = 60 })
				: new Grid { HeightRequest = 60 };
			collectionView.SetValue(property, content);
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;

				bool FillsViewport(Grid expectedView)
				{
					return recyclerView.GetAdapter()?.ItemCount == 1 &&
						recyclerView.Height > 1 &&
						recyclerView.FindViewHolderForAdapterPosition(0) is SimpleViewHolder holder &&
						ReferenceEquals(holder.View, expectedView) &&
						// EmptyView sizing round-trips through device-independent units.
						System.Math.Abs(holder.ItemView.Height - recyclerView.Height) <= 1;
				}

				await WaitForUIUpdate(frame, collectionView);
				await AssertEventually(() =>
				{
					var headerOrFooter = recyclerView.FindViewHolderForAdapterPosition(isHeader ? 0 : 1);
					return headerOrFooter?.ItemView.Height > 0 &&
						recyclerView.FindViewHolderForAdapterPosition(isHeader ? 1 : 0) is SimpleViewHolder holder &&
						ReferenceEquals(holder.View, initialEmptyView) &&
						holder.ItemView.Height > 0 &&
						holder.ItemView.Height < recyclerView.Height - 1;
				});

				collectionView.SetValue(property, null);
				await AssertEventually(() => FillsViewport(initialEmptyView));

				var replacementEmptyView = new Grid();
				collectionView.EmptyView = replacementEmptyView;
				await AssertEventually(() => FillsViewport(replacementEmptyView));
			});
		}

		[Theory(DisplayName = "ItemSpacing matches an up-front list after items are added, removed or replaced at runtime")]
		[InlineData(false, "Append")]
		[InlineData(false, "InsertAtStart")]
		[InlineData(false, "RemoveFromEnd")]
		[InlineData(false, "RemoveFromStart")]
		[InlineData(false, "Replace")]
		[InlineData(true, "Append")]
		[InlineData(true, "InsertAtStart")]
		[InlineData(true, "RemoveFromEnd")]
		[InlineData(true, "RemoveFromStart")]
		[InlineData(true, "Replace")]
		public async Task ItemSpacingIsUpdatedWhenItemsChangeAtRuntime(bool grid, string change)
		{
			SetupBuilder();

			var finalItems = grid ? new[] { "0", "1", "2", "3" } : new[] { "0", "1", "2" };

			var collectionView = new CollectionView
			{
				ItemsLayout = grid
					? new GridItemsLayout(2, ItemsLayoutOrientation.Vertical) { VerticalItemSpacing = 8 }
					: new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 },
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
			};

			// The CollectionView sizes to its content here, so spacing left on an outer edge shows up in its height
			var layout = new VerticalStackLayout { collectionView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var recyclerView = (RecyclerView)collectionView.Handler.PlatformView;

				collectionView.ItemsSource = new ObservableCollection<string>(finalItems);
				var expected = await GetSettledItemLayout(recyclerView, finalItems.Length);

				var items = new ObservableCollection<string>(change switch
				{
					"Append" => finalItems.Take(grid ? 2 : 1),
					"InsertAtStart" => finalItems.Skip(1),
					"RemoveFromEnd" => finalItems.Append("extra"),
					"RemoveFromStart" => finalItems.Prepend("extra"),
					_ => finalItems.Select((item, index) => index == 1 ? "replaced" : item),
				});
				collectionView.ItemsSource = items;
				await GetSettledItemLayout(recyclerView, items.Count);

				switch (change)
				{
					case "Append":
						while (items.Count < finalItems.Length)
						{
							items.Add(finalItems[items.Count]);
							await GetSettledItemLayout(recyclerView, items.Count);
						}
						break;
					case "InsertAtStart":
						items.Insert(0, finalItems[0]);
						break;
					case "RemoveFromEnd":
						items.RemoveAt(items.Count - 1);
						break;
					case "RemoveFromStart":
						items.RemoveAt(0);
						break;
					default:
						items[1] = finalItems[1];
						break;
				}

				Assert.Equal(expected, await GetSettledItemLayout(recyclerView, finalItems.Length));
			});

			static async Task<string> GetSettledItemLayout(RecyclerView recyclerView, int itemCount)
			{
				await AssertEventually(() => recyclerView.ChildCount == itemCount && !recyclerView.IsAnimating && !recyclerView.IsLayoutRequested, timeout: 5000);

				var tops = new int[itemCount];
				for (var i = 0; i < itemCount; i++)
				{
					var child = recyclerView.GetChildAt(i);
					tops[recyclerView.GetChildAdapterPosition(child)] = child.Top;
				}

				return $"item tops [{string.Join(", ", tops)}], height {recyclerView.Height}";
			}
		}

		[Fact(DisplayName = "Replacing an off-screen item does not recompute the spacing of the visible items")]
		public async Task ReplacingAnItemDoesNotRecomputeOtherItemOffsets()
		{
			SetupBuilder();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => $"{i}"));
			var collectionView = new CollectionView
			{
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 },
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = items,
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				var offsets = new ItemOffsetsCounter();
				recyclerView.AddItemDecoration(offsets);
				await AssertEventually(() => offsets.Count > 0 && !recyclerView.IsLayoutRequested);

				offsets.Count = 0;
				items[items.Count - 1] = "replaced";
				await AssertEventually(() => !recyclerView.IsLayoutRequested);

				// RecyclerView only recomputes the offsets of children whose decorations were invalidated
				Assert.Equal(0, offsets.Count);
			});
		}

		[Theory(DisplayName = "The ItemSpacing observer only reports insertions and removals in the last row")]
		[InlineData("Insert", 0, 1, false)]
		[InlineData("Insert", 98, 1, false)]
		[InlineData("Insert", 99, 1, true)]
		[InlineData("Remove", 0, 1, false)]
		[InlineData("Remove", 99, 1, false)]
		[InlineData("Remove", 100, 1, true)]
		[InlineData("Change", 99, 1, false)]
		[InlineData("Move", 99, 0, false)]
		[InlineData("Reset", 0, 0, false)]
		public void ItemSpacingObserverOnlyReportsLastRowChanges(string change, int positionStart, int itemCount, bool expected)
		{
			var calls = 0;

			// ItemCount is the count at the last layout pass; the change leaves 100 items in a list, so the last row starts at 99
			using var observer = new DataChangeObserver(_ => calls++, () => 1)
			{
				ItemCount = change switch { "Insert" => 100 - itemCount, "Remove" => 100 + itemCount, _ => 100 },
			};

			switch (change)
			{
				case "Insert":
					observer.OnItemRangeInserted(positionStart, itemCount);
					break;
				case "Remove":
					observer.OnItemRangeRemoved(positionStart, itemCount);
					break;
				case "Change":
					observer.OnItemRangeChanged(positionStart, itemCount);
					break;
				case "Move":
					observer.OnItemRangeMoved(positionStart, itemCount, 1);
					break;
				default:
					observer.OnChanged();
					break;
			}

			Assert.Equal(expected ? 1 : 0, calls);
		}

		[Fact(DisplayName = "The ItemSpacing observer applies every change since the last layout pass")]
		public void ItemSpacingObserverAppliesChangesSinceLastLayout()
		{
			var calls = 0;

			// One item at the last layout pass, then two appends dispatched before the next one
			using var observer = new DataChangeObserver(_ => calls++, () => 1) { ItemCount = 1 };
			observer.OnItemRangeInserted(1, 1);
			observer.OnItemRangeInserted(2, 1);
			Assert.Equal(2, calls);

			observer.OnItemRangeInserted(0, 1);
			observer.OnItemRangeRemoved(3, 1);
			Assert.Equal(3, calls);
			Assert.Equal(3, observer.ItemCount);

			// A reset can change the count in any way, so changes are reported until the next layout pass sets it again
			observer.OnChanged();
			observer.OnItemRangeInserted(0, 1);
			Assert.Equal(4, calls);
		}

		[Fact(DisplayName = "Inserting into the first group of a grouped CollectionView with item spacing does not count all groups")]
		public async Task GroupedInsertWithItemSpacingDoesNotCountAllGroups()
		{
			SetupBuilder();

			var groups = Enumerable.Range(0, 5).Select(g => new EnumerationCountingGroup(Enumerable.Range(0, 3).Select(i => $"{g}-{i}"))).ToList();
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 },
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = groups,
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertEventually(() => recyclerView.ChildCount > 0 && !recyclerView.IsLayoutRequested);

				var lastGroup = groups[groups.Count - 1];
				lastGroup.Enumerations = 0;
				groups[0].Add("new");

				// The notification uses the count from the last layout pass instead of counting every group again
				Assert.Equal(0, lastGroup.Enumerations);
			});
		}

		[Theory(DisplayName = "Inserting or removing an off-screen middle item does not recompute the spacing of the visible items")]
		[InlineData(true)]
		[InlineData(false)]
		public async Task OffscreenMiddleChangeDoesNotRecomputeOffsets(bool insert)
		{
			SetupBuilder();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => $"{i}"));
			var collectionView = new CollectionView
			{
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 },
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = items,
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				var offsets = new ItemOffsetsCounter();
				recyclerView.AddItemDecoration(offsets);
				await AssertEventually(() => offsets.Count > 0 && !recyclerView.IsLayoutRequested);

				offsets.Count = 0;
				if (insert)
					items.Insert(50, "new");
				else
					items.RemoveAt(50);
				await AssertEventually(() => !recyclerView.IsLayoutRequested);

				// The count from the last layout pass shows the change is far from the last row, so nothing is invalidated
				Assert.Equal(0, offsets.Count);
			});
		}

		[Fact(DisplayName = "Appending to a grid with only cross-axis spacing does not recompute the spacing of the visible items")]
		public async Task AppendingToGridWithCrossAxisSpacingDoesNotRecomputeOffsets()
		{
			SetupBuilder();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => $"{i}"));
			var collectionView = new CollectionView
			{
				ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical) { HorizontalItemSpacing = 8 },
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = items,
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				var offsets = new ItemOffsetsCounter();
				recyclerView.AddItemDecoration(offsets);
				await AssertEventually(() => offsets.Count > 0 && !recyclerView.IsLayoutRequested);

				offsets.Count = 0;
				items.Add("new");
				await AssertEventually(() => !recyclerView.IsLayoutRequested);

				// HorizontalItemSpacing is the same for every row, so the off-screen append changes no visible item's spacing
				Assert.Equal(0, offsets.Count);
			});
		}

		[Theory(DisplayName = "Inserting into a grouped CollectionView without scrolling-axis spacing does not count all groups")]
		[InlineData(0)]
		[InlineData(8)]
		public async Task GroupedInsertWithoutScrollingAxisSpacingDoesNotCountAllGroups(double crossAxisSpacing)
		{
			SetupBuilder();

			var groups = Enumerable.Range(0, 5).Select(g => new EnumerationCountingGroup(Enumerable.Range(0, 3).Select(i => $"{g}-{i}"))).ToList();
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical) { HorizontalItemSpacing = crossAxisSpacing },
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = groups,
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertEventually(() => recyclerView.ChildCount > 0 && !recyclerView.IsLayoutRequested);

				var lastGroup = groups[groups.Count - 1];
				lastGroup.Enumerations = 0;
				groups[0].Add("new");

				// Counting the items (ItemsViewAdapter.ItemCount) walks every group, so it would enumerate the last group
				Assert.Equal(0, lastGroup.Enumerations);
			});
		}

		class EnumerationCountingGroup : IEnumerable<string>, System.Collections.Specialized.INotifyCollectionChanged
		{
			readonly List<string> _items;

			public EnumerationCountingGroup(IEnumerable<string> items) => _items = new List<string>(items);

			public int Enumerations { get; set; }

			public event System.Collections.Specialized.NotifyCollectionChangedEventHandler CollectionChanged;

			public void Add(string item)
			{
				_items.Add(item);
				CollectionChanged?.Invoke(this, new System.Collections.Specialized.NotifyCollectionChangedEventArgs(
					System.Collections.Specialized.NotifyCollectionChangedAction.Add, item, _items.Count - 1));
			}

			public IEnumerator<string> GetEnumerator()
			{
				Enumerations++;
				return _items.GetEnumerator();
			}

			System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
		}

		class ItemOffsetsCounter : RecyclerView.ItemDecoration
		{
			public int Count { get; set; }

			public override void GetItemOffsets(global::Android.Graphics.Rect outRect, AView view, RecyclerView parent, RecyclerView.State state) => Count++;
		}

		[Fact]
		public async Task Issue30481CollectionViewProgressWidthUpdatesAfterScrolling()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
				handlers.AddHandler<BoxView, Microsoft.Maui.Controls.Handlers.BoxViewHandler>();
				handlers.AddHandler<ContentView, ContentViewHandler>();
			}));

			const int itemCount = 24;
			const int lastPosition = itemCount - 1;
			var items = new ObservableCollection<Issue30481Item>(
				Enumerable.Range(0, itemCount).Select(index => new Issue30481Item(index, 50)));

			var collectionView = new CollectionView
			{
				HeightRequest = 144,
				WidthRequest = 200,
				ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() =>
				{
					var row = new Grid { HeightRequest = 40 };
					row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
					row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(80)));

					var label = new Label();
					label.SetBinding(Label.TextProperty, nameof(Issue30481Item.JobNumber));
					row.Add(label);

					var progressBar = new Issue30481ProgressView
					{
						HeightRequest = 20,
						WidthRequest = 80,
						VerticalOptions = LayoutOptions.Center
					};
					progressBar.SetBinding(Issue30481ProgressView.ValueProperty, nameof(Issue30481Item.Percent));
					Grid.SetColumn(progressBar, 1);
					row.Add(progressBar);

					return row;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertProgressWidth(0, 40);

				for (var i = 0; i < items.Count; i++)
					items[i].Percent = 10 + i * 3;

				await AssertProgressWidth(0, 8);
				await AssertProgressWidth(1, 10.4);

				var layoutManager = Assert.IsType<LinearLayoutManager>(recyclerView.GetLayoutManager());
				var scrollStep = (int)recyclerView.Context.ToPixels(20);
				for (var step = 0; step < itemCount * 2; step++)
				{
					await InvokeOnMainThreadAsync(() => recyclerView.ScrollBy(0, scrollStep));
					var position = layoutManager.FindLastVisibleItemPosition();
					Assert.InRange(position, 0, lastPosition);
					await AssertProgressWidth(position, 80 * items[position].Percent / 100);
					if (position == lastPosition)
						break;
				}
				Assert.Equal(lastPosition, layoutManager.FindLastVisibleItemPosition());

				await InvokeOnMainThreadAsync(() => recyclerView.ScrollToPosition(0));
				await AssertProgressWidth(0, 8);
				await AssertProgressWidth(1, 10.4);

				async Task AssertProgressWidth(int position, double expectedWidth)
				{
					await AssertEventually(() =>
					{
						if (recyclerView.FindViewHolderForAdapterPosition(position) is not TemplatedItemViewHolder holder ||
							holder.View is not Grid row ||
							row.Children.Count < 2 ||
							row.Children[1] is not Issue30481ProgressView progressBar)
						{
							return false;
						}

						return System.Math.Abs(progressBar.Progress.Width - expectedWidth) < 1;
					},
					timeout: 5000,
					message: $"Progress width for item {position} did not reach {expectedWidth}.");
				}
			});
		}

		class Issue30481Item : INotifyPropertyChanged
		{
			double _percent;

			public Issue30481Item(int index, double percent)
			{
				JobNumber = $"J {index}";
				_percent = percent;
			}

			public string JobNumber { get; }

			public double Percent
			{
				get => _percent;
				set
				{
					if (_percent == value)
						return;

					_percent = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Percent)));
				}
			}

			public event PropertyChangedEventHandler PropertyChanged;
		}

		class Issue30481ProgressView : ContentView
		{
			public static readonly BindableProperty ValueProperty =
				BindableProperty.Create(nameof(Value), typeof(double), typeof(Issue30481ProgressView), 0d,
					propertyChanged: (bindable, _, _) => ((Issue30481ProgressView)bindable).UpdateProgressWidth());

			public Issue30481ProgressView()
			{
				var grid = new Grid();
				grid.Add(new BoxView { Color = Colors.Gray, HorizontalOptions = LayoutOptions.Fill });
				Progress = new BoxView { Color = Colors.Green, HorizontalOptions = LayoutOptions.Start };
				grid.Add(Progress);
				Content = grid;
			}

			public BoxView Progress { get; }

			public double Value
			{
				get => (double)GetValue(ValueProperty);
				set => SetValue(ValueProperty, value);
			}

			protected override void OnPropertyChanged(string propertyName = null)
			{
				base.OnPropertyChanged(propertyName);
				if (propertyName == nameof(Width))
					UpdateProgressWidth();
			}

			void UpdateProgressWidth()
			{
				if (Width > 0)
					Progress.WidthRequest = Width * Value / 100;
			}
		}
	}
}
