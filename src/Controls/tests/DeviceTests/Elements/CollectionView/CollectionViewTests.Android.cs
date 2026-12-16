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
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using AInsets = AndroidX.Core.Graphics.Insets;
using AView = Android.Views.View;
using MotionEvent = Android.Views.MotionEvent;
using MotionEventActions = Android.Views.MotionEventActions;
using ScrollView = Microsoft.Maui.Controls.ScrollView;
using ViewConfiguration = Android.Views.ViewConfiguration;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CollectionViewTests : ControlsHandlerTestBase
	{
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
		public async Task TemplateRootTapPreservesSelection(int requiredTaps, SelectionMode selectionMode, int tapCount, string pressScenario = "")
		{
			SetupBuilder();

			var item = new object();
			int selectionChanges = 0;
			int taps = 0;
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
			collectionView.SelectionChanged += (_, _) => selectionChanges++;
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);
				var recyclerView = handler.PlatformView;
				var holder = Assert.IsType<TemplatedItemViewHolder>(recyclerView.FindViewHolderForAdapterPosition(0));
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
		[InlineData(0, null, false)]
		[InlineData(0, null, true)]
		[InlineData(48, null, false)]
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
						Assert.IsType<Grid>(footer).RowDefinitions.Add(new RowDefinition(GridLength.Auto));
					if (footerHeight is double height)
						footer.HeightRequest = height;
					if (bindZeroHeight)
						footer.SetBinding(VisualElement.HeightRequestProperty, new Binding(".", source: 0d));
					if (bindDescendantHeight)
					{
						var child = new Grid();
						child.SetBinding(VisualElement.HeightRequestProperty, ".");
						Assert.IsAssignableFrom<Layout>(footer).Add(child);
					}
					else if (addEmptyChild)
					{
						if (footer is ContentView contentView)
							contentView.Content = emptyChildType == typeof(VerticalStackLayout) ? new VerticalStackLayout()
								: emptyChildType == typeof(HorizontalStackLayout) ? new HorizontalStackLayout() : new Grid();
						else
						{
							var layout = Assert.IsAssignableFrom<Layout>(footer);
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
						footer.SetBinding(VisualElement.OpacityProperty, new Binding(".") { FallbackValue = 1d });
					}
					else if (footerBinding == nameof(VisualElement.TranslationX))
						footer.SetBinding(VisualElement.TranslationXProperty, new Binding(".", source: 0d));
					else if (footerBinding == ContextBoundFooterTranslationX)
					{
						footer.SetBinding(VisualElement.TranslationXProperty, new Binding(".") { FallbackValue = 1d });
						Assert.Equal(1d, footer.TranslationX);
					}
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
						Assert.True(footer.GetIsBound(property));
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
					{
						footer.SetBinding(VisualElement.InputTransparentProperty, ".");
						Assert.True(footer.GetIsBound(VisualElement.InputTransparentProperty));
					}
					else if (footerBinding == nameof(VisualElement.InputTransparent))
					{
						bool inputTransparent = addEmptyChild && emptyChildType is null;
						footer.SetBinding(VisualElement.InputTransparentProperty, new Binding(".", source: inputTransparent));
						Assert.True(footer.GetIsBound(VisualElement.InputTransparentProperty));
						Assert.Equal(inputTransparent, footer.InputTransparent);
					}
					else if (footerBinding == nameof(VisualElement.IsEnabled))
						footer.SetBinding(VisualElement.IsEnabledProperty, new Binding(".", source: true));
					else if (footerBinding == nameof(VisualElement.IsVisible))
						footer.SetBinding(VisualElement.IsVisibleProperty, new Binding(".", source: false));
					else if (footerBinding == LiteralTrueFooterVisibility)
						footer.SetBinding(VisualElement.IsVisibleProperty, new Binding(".", source: true));
					else if (footerBinding == nameof(VisualElement.BackgroundColor))
					{
						footer.SetBinding(VisualElement.BackgroundColorProperty, new Binding(".", source: Colors.Red));
						Assert.Equal(Colors.Red, footer.BackgroundColor);
					}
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
					{
						footer.SetBinding(VisualElement.MinimumHeightRequestProperty, new Binding(".", source: 0d));
						Assert.Equal(0d, footer.MinimumHeightRequest);
					}
					else if (footerBinding == nameof(VisualElement.WidthRequest))
					{
						footer.SetBinding(VisualElement.WidthRequestProperty, new Binding(".", source: 100d));
						Assert.Equal(100d, footer.WidthRequest);
					}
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
						Assert.Equal(direction, footer.FlowDirection);
					}
					else if (footerBinding == nameof(Layout.Padding))
					{
						var layout = Assert.IsAssignableFrom<Layout>(footer);
						layout.Padding = new Thickness(1);
						layout.SetBinding(Layout.PaddingProperty, new Binding(".", source: new Thickness(0)));
						Assert.True(layout.Padding.IsEmpty);
					}
					else if (footerBinding == nameof(RowDefinition.HeightProperty))
					{
						var row = new RowDefinition();
						row.SetBinding(RowDefinition.HeightProperty, new Binding(".", source: new GridLength(0)));
						Assert.IsType<Grid>(footer).RowDefinitions.Add(row);
						Assert.Equal(new GridLength(0), row.Height);
					}
					else if (footerBinding == nameof(BindableObject.BindingContext))
						footer.SetBinding(BindableObject.BindingContextProperty, new Binding(".", source: new object()));
					else if (footerBinding == nameof(View.Margin))
					{
						footer.Margin = new Thickness(1);
						footer.SetBinding(View.MarginProperty, new Binding(".", source: new Thickness(0)));
						Assert.True(footer.Margin.IsEmpty);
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
				if (footerBinding is MemberBoundFooterClassId or ContextBoundFooterClassId or ContextBoundFooterOpacity or
					ContextBoundFooterAutomationId or ContextBoundFooterBackgroundColor or ContextBoundFooterDescription or ContextBoundFooterZIndex or
					ContextBoundFooterHeadingLevel or ContextBoundFooterTranslationX or
					ContextBoundFooterAnchorX or ContextBoundFooterAnchorY or ContextBoundFooterRotation or
					ContextBoundFooterRotationX or ContextBoundFooterRotationY)
				{
					// The zero-height footer may sit outside the first viewport.
					var footer = Assert.IsAssignableFrom<View>(collectionView.FooterTemplate.CreateContent());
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
						Assert.IsType<Grid>(footer).RowDefinitions.Add(new RowDefinition(GridLength.Auto));
					footer.SetBinding(SemanticProperties.HintProperty, ".");
					Assert.Null(SemanticProperties.GetHint(footer));
					Assert.Equal(-1d, footer.HeightRequest);
					return footer;
				})
			};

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
					footer.SetBinding(VisualElement.MinimumHeightRequestProperty, new Binding(".") { FallbackValue = 0d });
					Assert.Equal(0d, footer.MinimumHeightRequest);
					return footer;
				})
			};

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
					footer.SetBinding(View.MarginProperty, new Binding(".") { FallbackValue = new Thickness(0) });
					Assert.True(footer.Margin.IsEmpty);
					return footer;
				})
			};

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
					Assert.Equal(new GridLength(0), row.Height);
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
					{
						footer.SetBinding(VisualElement.WidthRequestProperty, new Binding(".", source: 100d));
						Assert.Equal(100d, footer.WidthRequest);
					}
					else if (leafBinding == nameof(SemanticProperties.DescriptionProperty))
						footer.SetBinding(SemanticProperties.DescriptionProperty, new Binding(".", source: "footer"));
					else if (!definitionOnly && rowOnRoot && !addEmptySibling && footerType != typeof(FooterGrid))
						footer.SetBinding(VisualElement.BackgroundProperty, new Binding(".", source: new SolidColorBrush(Colors.Red)));
					else if (!definitionOnly)
						footer.SetBinding(VisualElement.ScaleProperty, new Binding(".", source: 1d));
					return footer;
				})
			};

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
					Assert.Equal(0d, footer.TranslationX);
					Assert.Equal(-1d, footer.HeightRequest);
					return footer;
				}),
				EmptyView = empty
			};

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
						Assert.IsType<VerticalFooterStackWithDisabledHeight>(footer).Add(new Grid());
					View triggerTarget = footer;
					if (triggerOnChild)
					{
						triggerTarget = new Grid();
						Assert.IsType<ContentView>(footer).Content = triggerTarget;
					}
					else if (addCustomGridChild)
					{
						triggerTarget = new FooterGridWithDisabledHeight();
						var grid = Assert.IsType<Grid>(footer);
						if (addEmptyGridSibling)
							grid.Add(new Grid());
						grid.Add(triggerTarget);
					}
					else if (addCustomStackChild)
					{
						triggerTarget = new HorizontalFooterStackWithDisabledHeight();
						Assert.IsType<ContentView>(footer).Content = triggerTarget;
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
					Assert.True(footer.IsEnabled);
					if (triggerOnChild || addCustomGridChild || addCustomStackChild)
						Assert.True(triggerTarget.IsEnabled);
					Assert.Equal(useBoundZeroHeight ? 0d : -1d, triggerTarget.HeightRequest);
					if (useBoundZeroHeight)
						Assert.Equal(-1d, footer.MinimumHeightRequest);
					return footer;
				}),
				EmptyView = empty
			};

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
							Assert.IsAssignableFrom<Layout>(footer).Add(sizingView);
					}

					if (useVisualState)
					{
						var normal = new VisualState { Name = VisualStateManager.CommonStates.Normal };
						if (normalConstrainsHeight)
						{
							Assert.IsType<Grid>(sizingView).Add(new BoxView { HeightRequest = 48 });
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
							footer.SetBinding(VisualElement.IsEnabledProperty, new Binding(".") { FallbackValue = true });
						else
							footer.SetBinding(VisualElement.IsEnabledProperty, new Binding(nameof(FooterLayout.IsEnabled)) { FallbackValue = true });
						Assert.True(footer.IsEnabled);
						Assert.True(sizingView.IsEnabled);
						Assert.Equal(-1d, sizingView.HeightRequest);
						if (normalConstrainsHeight)
							Assert.Equal(0d, sizingView.MaximumHeightRequest);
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
						Assert.Null(footer.AutomationId);
						Assert.True(footer.IsEnabled);
						Assert.Equal(-1d, footer.HeightRequest);
					}
					else if (useTranslationX)
					{
						footer.Triggers.Add(new Trigger(footer.GetType())
						{
							Property = VisualElement.TranslationXProperty,
							Value = 1d,
							Setters = { new Setter { Property = VisualElement.HeightRequestProperty, Value = 48d } }
						});
						footer.SetBinding(VisualElement.TranslationXProperty, new Binding(".") { FallbackValue = 0d });
						Assert.Equal(0d, footer.TranslationX);
						Assert.Equal(-1d, footer.HeightRequest);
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
						footer.SetBinding(property, new Binding(useOpacity || useZIndex ? "." : nameof(FooterLayout.IsEnabled))
						{
							FallbackValue = useOpacity ? (object)(useExitAction ? 0.5d : 1d) : useZIndex ? (object)0 : true
						});
						if (useOpacity)
							Assert.Equal(useExitAction ? 0.5d : 1d, footer.Opacity);
						else if (useZIndex)
							Assert.Equal(0, footer.ZIndex);
						else
							Assert.True(footer.IsEnabled);
						Assert.Equal(-1d, footer.HeightRequest);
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
						Assert.Equal(0d, sizingView.HeightRequest);
					}
					return footer;
				}),
				EmptyView = empty
			};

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
					Assert.Contains(side, logicalChildren);

					adapter.OnViewRecycled(holder);
					Assert.Null(side.Parent);
					Assert.DoesNotContain(side, logicalChildren);
					nativeChild.Alpha = 1;
					adapter.OnBindViewHolder(holder, position);
					Assert.Equal(0.5f, nativeChild.Alpha);
					Assert.Equal(restoreLogicalChild, logicalChildren.Contains(side));
					container.RequestLayout();
					container.Measure(
						AView.MeasureSpec.MakeMeasureSpec(container.Width, global::Android.Views.MeasureSpecMode.Exactly),
						AView.MeasureSpec.MakeMeasureSpec(container.Height, global::Android.Views.MeasureSpecMode.Exactly));

					await AssertEventually(() => ReferenceEquals(side.Parent, collection));
					Assert.Equal(1, container.ChildCount);
					Assert.Same(nativeChild, container.GetChildAt(0));
					Assert.Same(adapter.SideContext, side.BindingContext);
					Assert.Contains(side, logicalChildren);
					Assert.Equal(logicalChildCount, logicalChildren.Count);

					side.WidthRequest = 70;
					await AssertEventually(() => container.Width == (int)recycler.Context.ToPixels(70));
					Assert.Same(holder, recycler.FindViewHolderForAdapterPosition(position));
					await AssertHorizontalEmptyViewLayout(recycler, !useFooter, useFooter, 0);

					adapter.OnViewRecycled(holder);
					Assert.DoesNotContain(side, logicalChildren);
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
				Assert.Contains(side, logicalChildren);

				adapter.OnViewRecycled(holder);
				Assert.Equal(0, container.ChildCount);
				Assert.Null(side.Parent);
				Assert.DoesNotContain(side, logicalChildren);
				adapter.OnBindViewHolder(holder, position);
				Assert.Equal(1, container.ChildCount);
				Assert.Same(nativeChild, container.GetChildAt(0));
				Assert.Same(collectionView, side.Parent);
				Assert.Contains(side, logicalChildren);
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

		static Task AssertHorizontalEmptyViewLayout(RecyclerView recyclerView, bool hasHeader, bool hasFooter, double spacing)
		{
			return AssertEventually(() =>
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
			}, timeout: 5000, message: "The EmptyView and header/footer did not fit inside the horizontal viewport.");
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

			public void NotifyDataSetChanged()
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
