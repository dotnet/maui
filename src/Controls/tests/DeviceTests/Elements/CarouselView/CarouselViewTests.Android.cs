using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using AView = Android.Views.View;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CarouselViewTests
	{
		[Theory(DisplayName = "Position Initializes Correctly")]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		public async Task PositionInitializesCorrectly(int position)
		{
			SetupBuilder();

			var expected = position;

			ObservableCollection<int> data = new ObservableCollection<int>()
			{
				1,
				2,
				3
			};

			var template = new DataTemplate(() =>
			{
				var label = new Label();

				return new Grid()
				{
					label
				};
			});

			var carouselView = new CarouselView()
			{
				ItemTemplate = template,
				ItemsSource = data,
				Position = expected
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async (handler) =>
			{
				await handler.PlatformView.WaitForLayoutOrNonZeroSize();

				var platformPosition = GetPlatformPosition(handler);
				Assert.True(CheckPosition(platformPosition, position));
			});
		}

		[Theory(DisplayName = "Position Initializes Correctly When ItemsSource Creates New Items On Each Enumeration")]
		[InlineData(0, true)]
		[InlineData(1, true)]
		[InlineData(2, true)]
		[InlineData(0, false)]
		[InlineData(1, false)]
		[InlineData(2, false)]
		public async Task PositionInitializesCorrectlyWhenItemsSourceCreatesNewItems(int position, bool loop)
		{
			// https://github.com/dotnet/maui/issues/32037
			SetupBuilder();

			// Each enumeration creates new item instances, so the CurrentItem picked from one
			// enumeration is not found in the next one
			var data = Enumerable.Range(0, 3).Select(index => new CarouselItem(index));

			var template = new DataTemplate(() =>
			{
				var label = new Label();

				return new Grid()
				{
					label
				};
			});

			var carouselView = new CarouselView()
			{
				ItemTemplate = template,
				ItemsSource = data,
				Loop = loop,
				Position = position
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async (handler) =>
			{
				await handler.PlatformView.WaitForLayoutOrNonZeroSize();

				Assert.Equal(position, carouselView.Position);
				var currentItem = Assert.IsType<CarouselItem>(carouselView.CurrentItem);
				Assert.Equal(position, currentItem.Index);

				var platformPosition = GetPlatformPosition(handler);
				Assert.True(CheckPosition(platformPosition, position));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SelectingCurrentItemInsideCurrentItemChangedUpdatesRenderedItem(bool loop)
		{
			SetupBuilder();

			var items = new[] { "A", "B", "C" };
			var carouselView = new CarouselView
			{
				ItemsSource = items,
				Loop = loop,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await recyclerView.WaitForLayoutOrNonZeroSize();

				Label GetCenteredLabel()
				{
					var cell = recyclerView.FindChildViewUnder(
						recyclerView.Width / 2f, recyclerView.Height / 2f) as ItemContentView;
					return cell?.View as Label;
				}

				await AssertEventually(
					() => carouselView.Position == 0
						&& Equals(carouselView.CurrentItem, items[0])
						&& Equals(GetCenteredLabel()?.BindingContext, items[0]),
					message: "The carousel should initially display A.");

				bool redirected = false;
				carouselView.CurrentItemChanged += (_, args) =>
				{
					if (!redirected && Equals(args.CurrentItem, items[1]))
					{
						redirected = true;
						carouselView.CurrentItem = items[2];
					}
				};

				// Use the next native adapter position, including the virtual range in loop mode.
				// This exercises renderer synchronization without a MAUI ScrollTo request in flight.
				var initialCell = recyclerView.FindChildViewUnder(
					recyclerView.Width / 2f, recyclerView.Height / 2f);
				Assert.NotNull(initialCell);
				var initialAdapterPosition = recyclerView.GetChildAdapterPosition(initialCell);
				Assert.NotEqual(RecyclerView.NoPosition, initialAdapterPosition);
				recyclerView.SmoothScrollToPosition(initialAdapterPosition + 1);

				var synchronized = await Wait(
					() => redirected
						&& Equals(carouselView.CurrentItem, items[2])
						&& carouselView.Position == 2
						&& recyclerView.ScrollState == RecyclerView.ScrollStateIdle
						&& Equals(GetCenteredLabel()?.BindingContext, items[2])
						&& GetCenteredLabel()?.Text == items[2]);

				var finalLabel = GetCenteredLabel();
				Assert.True(synchronized,
					$"Loop={loop}, Redirected={redirected}, CurrentItem={carouselView.CurrentItem}, " +
					$"Position={carouselView.Position}, ScrollState={recyclerView.ScrollState}, " +
					$"CenteredItem={finalLabel?.BindingContext}, RenderedText={finalLabel?.Text}. " +
					"Expected CurrentItem C, Position 2, and C rendered at the center after scrolling settles.");

				Assert.True(redirected);
				Assert.Equal(items[2], carouselView.CurrentItem);
				Assert.Equal(2, carouselView.Position);
				var centeredLabel = Assert.IsType<Label>(GetCenteredLabel());
				Assert.Equal(items[2], centeredLabel.BindingContext);
				Assert.Equal(items[2], centeredLabel.Text);
			});
		}

		[Theory]
		[InlineData("D", false)]
		[InlineData("A", false)]
		[InlineData("X", true)]
		public Task IndexlessReplacementPreservesPositionAndUpdatesCurrentItem(string replacement, bool replaceRange)
			=> VerifyIndexlessCollectionChange(2, "C", 2, replacement, items =>
			{
				if (replaceRange)
					items.ReplaceRange(2, 2, replacement, "Y");
				else
					items.Replace(2, replacement);
			});

		[Fact]
		public Task IndexlessInsertionPreservesCurrentItem()
			=> VerifyIndexlessCollectionChange(1, "B", 2, "B", items => items.InsertFirst("X"));

		[Fact]
		public Task AmbiguousIndexlessInsertionPreservesCurrentItem()
			=> VerifyIndexlessCollectionChange(2, "B", 3, "B", items => items.InsertFirst("A"),
				new[] { "A", "A", "B", "C" }, "insert:0:1");

		[Fact]
		public Task UnequalIndexlessReplacementPreservesPositionAndUpdatesCurrentItem()
			=> VerifyIndexlessCollectionChange(2, "C", 2, "X", items => items.ReplaceRange(2, 1, "X", "Y"));

		[Theory]
		[InlineData(0, 1, true)]
		[InlineData(3, 4, false)]
		[InlineData(0, 1, false, 2, 2)]
		[InlineData(0, 1, false, 3, 3)]
		[InlineData(1, 2, true, 0)]
		[InlineData(1, 2, true, 0, 3)]
		[InlineData(0, 1, false, 0, -1, false)]
		[InlineData(1, 2, false, 0, -1, true, ItemsUpdatingScrollMode.KeepItemsInView, false)]
		[InlineData(1, 2, true, 0, -1, true, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(3, 4, false, 0, -1, true, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(0, 1, false, 3, -1, true, ItemsUpdatingScrollMode.KeepLastItemInView, false)]
		[InlineData(0, 1, true, 3, -1, true, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(2, 3, false, 3, -1, false, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		public async Task NonloopingTailRemovalOvertakesOnlyBackgroundMovesDisjointFromSelectionAndTail(int from, int to, bool inline,
			int selectedPosition = 2, int replacementIndex = -1, bool checkSelection = true,
			ItemsUpdatingScrollMode scrollMode = ItemsUpdatingScrollMode.KeepScrollOffset, bool synchronousMove = false)
		{
			SetupBuilder();
			var items = new ObservableCollection<object> { "A", "B", "C", "D", "E" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				Position = selectedPosition,
				CurrentItem = items[selectedPosition],
				ItemsUpdatingScrollMode = scrollMode,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => GetPlatformPosition(handler) == selectedPosition &&
					Equals(carousel.CurrentItem, items[selectedPosition]));
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				using var observer = new ReplacementObserver();
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Task.Run(() =>
					{
						items.Move(from, to);
						if (replacementIndex >= 0)
							items[replacementIndex] = "X";
					}).GetAwaiter().GetResult();
					var removed = items[4];
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousMoveSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronousMove);
						items.RemoveAt(4);
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}

					const string removal = "remove:4:1";
					var move = $"move:{from}:{to}:1";
					Assert.Equal(inline ? 4 : 5, adapter.ItemCount);
					Assert.Equal(inline ? -1 : to == 4 ? 3 : 4, adapter.GetPositionForItem(removed));
					Assert.Equal(inline ? new[] { removal } : Array.Empty<string>(), observer.Events);

					await AssertEventually(() => !adapter.CollectionChangedDispatcher.HasPendingChanges);
					var backgroundEvents = replacementIndex >= 0 ? new[] { move, $"change:{replacementIndex}:1" } : new[] { move };
					Assert.Equal(inline ? backgroundEvents.Prepend(removal) : backgroundEvents.Append(removal), observer.Events);
					Assert.Equal(items.Count, adapter.ItemCount);
					Assert.Equal(-1, adapter.GetPositionForItem(removed));
					for (var i = 0; i < items.Count; i++)
						Assert.Equal(i, adapter.GetPositionForItem(items[i]));
					if (checkSelection)
						await AssertEventually(() => carousel.Position == selectedPosition && GetPlatformPosition(handler) == selectedPosition &&
							Equals(carousel.CurrentItem, items[selectedPosition]));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task LoopingIndexlessReplaceRefreshesVisibleItem(bool ambiguous, bool live)
		{
			SetupBuilder();
			var items = new IndexlessCarouselItems(ambiguous ? new[] { "A", "A", "C", "D" } : new[] { "A", "B", "C", "D" });
			var position = ambiguous ? 0 : 2;
			var before = ambiguous ? "A" : "C";
			var after = ambiguous ? "A" : "X";
			var carousel = new CarouselView
			{
				Loop = true,
				ItemsSource = items,
				Position = position,
				CurrentItem = before,
				IsScrollAnimated = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			const string switchName = ItemsSourceFactory.LiveEnumerableSwitch;
			AppContext.TryGetSwitch(switchName, out var originalValue);
			AppContext.SetSwitch(switchName, live);
			try
			{
				await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, CheckReplacement);
			}
			finally
			{
				AppContext.SetSwitch(switchName, originalValue);
			}

			async Task CheckReplacement(CarouselViewHandler handler)
			{
				AppContext.SetSwitch(switchName, originalValue);
				var recyclerView = handler.PlatformView;
				await recyclerView.WaitForLayoutOrNonZeroSize();

				AView CenteredCell() => recyclerView.FindChildViewUnder(recyclerView.Width / 2f, recyclerView.Height / 2f);
				bool Shows(string value)
				{
					var label = (CenteredCell() as ItemContentView)?.View as Label;
					return carousel.Position == position && Equals(carousel.CurrentItem, value)
						&& Equals(label?.BindingContext, value) && label?.Text == value;
				}

				await AssertEventually(() => Shows(before), message: "Expected the original item at the center.");
				var virtualPosition = recyclerView.GetChildAdapterPosition(CenteredCell());
				Assert.True(virtualPosition >= 4);
				Assert.Equal(position, virtualPosition % 4);

				var adapter = recyclerView.GetAdapter();
				using var observer = new ReplacementObserver();
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					items.Replace(position, after);
					Assert.Equal(ambiguous || live ? new[] { "reset" } :
						new[] { $"change:{position}:1", $"change:{virtualPosition}:1" }, observer.Events);
					await AssertEventually(() => Shows(after), message: "Expected the replacement at the same logical position.");
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			}
		}

		[Fact]
		public async Task LoopingIndexlessAppendRefreshesVirtualAdapter()
		{
			SetupBuilder();
			var items = new LoopingReplayItems { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				Position = 1,
				CurrentItem = "B",
				IsScrollAnimated = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => GetPlatformPosition(handler) % 3 == 1 && Equals(carousel.CurrentItem, "B"));

				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				var virtualCount = adapter.ItemCount;
				using var observer = new ReplacementObserver();
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					items.AppendWithoutIndex("D");
					Assert.Equal(new[] { "reset" }, observer.Events);
					Assert.Equal(virtualCount, adapter.ItemCount);
					Assert.Equal("D", adapter.ItemsSource.GetItem(3));
					await AssertEventually(() => GetPlatformPosition(handler) % 4 == 1 && Equals(carousel.CurrentItem, "B"));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Fact]
		public async Task ReplacingTemplateReleasesRetiredObservableSnapshot()
		{
			SetupBuilder();
			var items = new IndexlessCarouselItems(new[] { "A", "B", "C" });
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var retired = ReplaceTemplateAndGetRetiredSnapshot(carousel, recycler);
				var active = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());

				items.Clear();
				await AssertEventually(() => active.ItemsSource.Count == 0);
				await AssertEventually(() =>
				{
					GC.Collect();
					GC.WaitForPendingFinalizers();
					GC.Collect();
					return !retired.IsAlive;
				}, message: "The active carousel retained the retired adapter's snapshot.");
				GC.KeepAlive(recycler);
				GC.KeepAlive(items);
			});
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference ReplaceTemplateAndGetRetiredSnapshot(CarouselView carousel, RecyclerView recycler)
		{
			var oldAdapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
			var oldSource = Assert.IsType<ObservableItemsSource>(oldAdapter.ItemsSource);
			var snapshot = Assert.IsType<MarshalingObservableCollection.OwnedSnapshot>(oldSource.Snapshot);
			carousel.ItemTemplate = new DataTemplate(() => new Grid());
			Assert.NotSame(oldAdapter, recycler.GetAdapter());
			return new WeakReference(snapshot);
		}

		[Theory]
		[InlineData(false, false, 3, -1)]
		[InlineData(true, false, 4, 3)]
		[InlineData(false, true, 3, -1)]
		[InlineData(true, true, 4, 3)]
		public async Task LiveEnumerableSwitchRestoresEarlySubscriberAdapterReads(bool live, bool loop, int expectedCount, int expectedPosition)
		{
			SetupBuilder();
			var items = new IndexlessCarouselItems(new[] { "A", "B", "B" });
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = loop,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};
			ItemsViewAdapter<CarouselView, IItemsViewSource> adapter = null;
			var earlyCount = -1;
			var earlyPosition = -1;
			items.CollectionChanged += (_, args) =>
			{
				if (args.Action != NotifyCollectionChangedAction.Add)
					return;

				earlyCount = adapter.ItemsSource.Count;
				earlyPosition = adapter.GetPositionForItem("D");
			};

			const string switchName = ItemsSourceFactory.LiveEnumerableSwitch;
			AppContext.TryGetSwitch(switchName, out var originalValue);
			try
			{
				AppContext.SetSwitch(switchName, live);
				await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
				{
					AppContext.SetSwitch(switchName, originalValue);
					var recycler = handler.PlatformView;
					await recycler.WaitForLayoutOrNonZeroSize();
					await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
					adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
					var initialNativeCount = adapter.ItemCount;
					using var observer = new ReplacementObserver();
					adapter.RegisterAdapterDataObserver(observer);
					try
					{
						if (loop)
							items.AppendWithIndex("D");
						else
							items.AppendWithoutIndex("D");
						Assert.Equal(expectedCount, earlyCount);
						Assert.Equal(expectedPosition, earlyPosition);
						Assert.Equal(4, adapter.ItemsSource.Count);
						Assert.Equal(3, adapter.GetPositionForItem("D"));
						if (loop)
						{
							Assert.Equal(new[] { "insert:3:1" }, observer.Events);
							Assert.Equal(initialNativeCount, adapter.ItemCount);
							await AssertEventually(() => ReferenceEquals(adapter, recycler.GetAdapter()) &&
								carousel.Position == 0 && Equals(carousel.CurrentItem, "A") &&
								GetPlatformPosition(handler) is var position && position >= 0 && position % 4 == 0);
							return;
						}
						Assert.Equal(4, adapter.ItemCount);

						items.RemoveWithoutIndex(2);
						Assert.Equal(new[] { "insert:3:1", "reset" }, observer.Events);
						Assert.Equal(3, adapter.ItemCount);
						Assert.Equal(2, adapter.GetPositionForItem("D"));
						await AssertEventually(() => Equals(carousel.CurrentItem, "A") && carousel.Position == 0);
					}
					finally
					{
						adapter.UnregisterAdapterDataObserver(observer);
					}
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, originalValue);
			}
		}

		[Theory]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, false, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, false, false, 3)]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, false, false, 0)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, false, false, 3)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, false, false, 0)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, false, false, 3)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, false, false, 0)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, false, false, 2)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, false, true, 2)]
		public async Task DisjointMainThreadReplacementKeepsImmediateCarouselLookup(ItemsUpdatingScrollMode mode, bool loop = false,
			bool replaceCurrent = false, int pendingInsertIndex = -1)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = loop,
				ItemsUpdatingScrollMode = mode,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				carousel.CurrentItem = replaceCurrent ? "B" : "C";
				var currentIndex = replaceCurrent ? 1 : 2;
				await AssertEventually(() => carousel.Position == currentIndex &&
					GetPlatformPosition(handler) is var position && position >= 0 && position % items.Count == currentIndex);
				var before = GetPlatformPosition(handler);
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				using var observer = new ReplacementObserver();
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Task.Run(() =>
					{
						if (pendingInsertIndex >= 0)
							items.Insert(pendingInsertIndex, "D");
						else
							items[0] = "X";
					}).GetAwaiter().GetResult();
					items[1] = "Y";
					var deferred = pendingInsertIndex == 0 || (pendingInsertIndex == 2 && replaceCurrent);
					Assert.Equal(deferred ? -1 : 1, adapter.GetPositionForItem("Y"));
					Assert.Equal(currentIndex, carousel.Position);
					Assert.Equal(deferred ? null : "change:1:1", observer.Events.FirstOrDefault());
					if (!loop && pendingInsertIndex < 0)
						carousel.CurrentItem = "Y";
					await AssertEventually(() => !adapter.CollectionChangedDispatcher.HasPendingChanges);
					if (pendingInsertIndex < 0)
						await AssertEventually(() => carousel.Position == (loop ? currentIndex : 1) &&
							GetPlatformPosition(handler) == (loop ? before : 1) && Equals(carousel.CurrentItem, loop && !replaceCurrent ? "C" : "Y"));
					Assert.Equal(pendingInsertIndex switch
					{
						0 => new[] { "insert:0:1", "change:1:1" },
						2 => deferred ? new[] { "insert:2:1", "change:1:1" } : new[] { "change:1:1", "insert:2:1" },
						3 => new[] { "change:1:1", "insert:3:1" },
						_ => new[] { "change:1:1", "change:0:1" }
					},
						loop ? observer.Events.Where(change => change is "change:1:1" or "change:0:1") : observer.Events);
					if (pendingInsertIndex == 2)
						await AssertEventually(() => carousel.Position == 3 && GetPlatformPosition(handler) == 3 &&
							Equals(carousel.CurrentItem, "C"));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, 0, 0, true)]
		[InlineData(true, 0, 0, true)]
		[InlineData(false, 2, 0, false)]
		[InlineData(true, 2, 0, false)]
		[InlineData(true, 0, 1, true)]
		[InlineData(true, 0, 2, false)]
		[InlineData(true, 0, 0, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, 0, 1, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, 0, 2, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, 2, 0, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, 0, 0, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, 2, 0, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, 0, 0, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(false, 0, 1, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(false, 2, 0, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, 0, 0, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, 1, 0, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, 2, 0, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, 0, 2, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		public async Task DisjointMoveOrRemovalKeepsImmediateCarouselLookup(bool remove, int replacementIndex, int position, bool inline,
			ItemsUpdatingScrollMode mode = ItemsUpdatingScrollMode.KeepScrollOffset)
		{
			SetupBuilder();
			var items = new ObservableCollection<object> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = mode,
				IsScrollAnimated = false,
				Position = position,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => GetPlatformPosition(handler) == position && Equals(carousel.CurrentItem, items[position]));
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				using var observer = new ReplacementObserver();
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Task.Run(() => items[replacementIndex] = "X").GetAwaiter().GetResult();
					if (remove)
						items.RemoveAt(2);
					else
						items.Move(1, 2);

					var structuralEvent = remove ? "remove:2:1" : "move:1:2:1";
					var replacementEvent = $"change:{replacementIndex}:1";
					Assert.Equal(remove && inline ? 2 : 3, adapter.ItemCount);
					if (remove && replacementIndex != 2)
						Assert.Equal(inline ? -1 : 2, adapter.GetPositionForItem("C"));
					Assert.Equal(!remove && inline ? 2 : 1, adapter.GetPositionForItem("B"));
					Assert.Equal(inline ? new[] { structuralEvent } : Array.Empty<string>(), observer.Events);
					var expectedPosition = mode == ItemsUpdatingScrollMode.KeepLastItemInView ? items.Count - 1 :
						Math.Min(position, items.Count - 1);
					await AssertEventually(() => !adapter.CollectionChangedDispatcher.HasPendingChanges);
					if (!remove || mode != ItemsUpdatingScrollMode.KeepItemsInView || position == 0)
						await AssertEventually(() => carousel.Position == expectedPosition && GetPlatformPosition(handler) == expectedPosition &&
							Equals(carousel.CurrentItem, items[expectedPosition]),
							message: "The logical selection and visible item did not converge after the queued structural change.");
					Assert.Equal(inline ? new[] { structuralEvent, replacementEvent } : new[] { replacementEvent, structuralEvent }, observer.Events);
					Assert.Equal(items.Count, adapter.ItemCount);
					for (var i = 0; i < items.Count; i++)
						Assert.Equal(i, adapter.GetPositionForItem(items[i]));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, 4, false)]
		[InlineData(true, 4, true)]
		[InlineData(true, 2, false)]
		[InlineData(false, 4, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, 4, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, 2, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, 0, false, ItemsUpdatingScrollMode.KeepLastItemInView, 4)]
		[InlineData(true, 0, true, ItemsUpdatingScrollMode.KeepLastItemInView, 4)]
		[InlineData(true, 2, false, ItemsUpdatingScrollMode.KeepLastItemInView, 4)]
		[InlineData(true, 4, false, ItemsUpdatingScrollMode.KeepLastItemInView, 4)]
		[InlineData(true, 0, false, ItemsUpdatingScrollMode.KeepLastItemInView, 1)]
		public async Task LoopingMoveSwitchOvertakesOnlyDisjointBackgroundReplacements(bool synchronous, int replacementIndex, bool inline,
			ItemsUpdatingScrollMode mode = ItemsUpdatingScrollMode.KeepScrollOffset, int selectedIndex = 0)
		{
			SetupBuilder();
			var items = new ObservableCollection<object> { "A", "B", "C", "D", "E" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				CurrentItem = items[selectedIndex],
				ItemsUpdatingScrollMode = mode,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = Assert.IsType<MauiCarouselRecyclerView>(handler.PlatformView);
				await AssertEventually(() => recycler.IsInitialized && carousel.Position == selectedIndex &&
					ReferenceEquals(carousel.CurrentItem, items[selectedIndex]) && GetPlatformPosition(handler) > 0 &&
					GetPlatformPosition(handler) % items.Count == selectedIndex && recycler.ScrollState == RecyclerView.ScrollStateIdle);
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				using var observer = new ReplacementObserver();
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousMoveSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						// A replacement at the selected index should block overtaking even if it keeps the same item.
						var replacement = replacementIndex == selectedIndex ? items[selectedIndex] : "X";
						Task.Run(() => items[replacementIndex] = replacement).GetAwaiter().GetResult();
						items.Move(2, 3);
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}

					const string move = "move:2:3:1";
					var replace = $"change:{replacementIndex}:1";
					Assert.Equal(inline ? 3 : 2, adapter.GetPositionForItem("C"));
					Assert.Equal(inline ? new[] { move } : Array.Empty<string>(), observer.Events);
					await AssertEventually(() => !adapter.CollectionChangedDispatcher.HasPendingChanges);
					Assert.Equal(inline ? new[] { move, replace } : new[] { replace, move },
						observer.Events.Where(change => change == move || change == replace));
					for (var i = 0; i < items.Count; i++)
						Assert.Equal(i, adapter.GetPositionForItem(items[i]));
					var expectedPosition = mode == ItemsUpdatingScrollMode.KeepLastItemInView ? items.Count - 1 : selectedIndex;
					await AssertEventually(() => carousel.Position == expectedPosition && Equals(carousel.CurrentItem, items[expectedPosition]) &&
						GetPlatformPosition(handler) > 0 && GetPlatformPosition(handler) % items.Count == expectedPosition);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		public async Task NonloopingMoveSwitchOvertakesOnlyDisjointBackgroundMoves(bool synchronous, bool overlaps,
			ItemsUpdatingScrollMode scrollMode = ItemsUpdatingScrollMode.KeepScrollOffset, bool touchesSelection = false)
		{
			SetupBuilder();
			var items = new ObservableCollection<object> { "A", "B", "C", "D", "E" };
			var keepLastItem = scrollMode == ItemsUpdatingScrollMode.KeepLastItemInView;
			var startPosition = keepLastItem ? 4 : 2;
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				Position = startPosition,
				CurrentItem = items[startPosition],
				ItemsUpdatingScrollMode = scrollMode,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => GetPlatformPosition(handler) == startPosition && Equals(carousel.CurrentItem, items[startPosition]));
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				using var observer = new ReplacementObserver();
				adapter.RegisterAdapterDataObserver(observer);
				const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousMoveSwitch;
				AppContext.TryGetSwitch(switchName, out var originalValue);
				var inline = synchronous && !overlaps && !touchesSelection;
				try
				{
					var (from, to) = keepLastItem
						? touchesSelection ? (3, 4) : overlaps ? (3, 2) : (0, 1)
						: touchesSelection ? (2, 3) : overlaps ? (1, 0) : (3, 4);
					var (foregroundFrom, foregroundTo) = keepLastItem && !touchesSelection ? (2, 3) : (0, 1);
					var movedItem = items[foregroundFrom];
					Task.Run(() => items.Move(from, to)).GetAwaiter().GetResult();
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						items.Move(foregroundFrom, foregroundTo);
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}

					var foreground = $"move:{foregroundFrom}:{foregroundTo}:1";
					var background = $"move:{from}:{to}:1";
					Assert.Equal(inline ? foregroundTo : foregroundFrom, adapter.GetPositionForItem(movedItem));
					Assert.Equal(inline ? new[] { foreground } : Array.Empty<string>(), observer.Events);
					await AssertEventually(() => observer.Events.Count == 2 && !adapter.CollectionChangedDispatcher.HasPendingChanges);
					Assert.Equal(inline ? new[] { foreground, background } : new[] { background, foreground }, observer.Events);
					Assert.Equal(items.IndexOf(movedItem), adapter.GetPositionForItem(movedItem));
					var expectedPosition = scrollMode == ItemsUpdatingScrollMode.KeepItemsInView ? 0 : startPosition;
					await AssertEventually(() => carousel.Position == expectedPosition &&
						Equals(carousel.CurrentItem, items[expectedPosition]));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(0, true)]
		[InlineData(2, false)]
		[InlineData(4, false)]
		public async Task DisjointMoveBeforeLastCarouselSelectionKeepsImmediateLookup(int replacementIndex, bool inline)
		{
			SetupBuilder();
			var items = new ObservableCollection<object> { "A", "B", "C", "D", "E" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView,
				IsScrollAnimated = false,
				Position = 4,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => GetPlatformPosition(handler) == 4 && Equals(carousel.CurrentItem, "E"));
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				using var observer = new ReplacementObserver();
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Task.Run(() => items[replacementIndex] = "X").GetAwaiter().GetResult();
					items.Move(1, 2);

					const string move = "move:1:2:1";
					var replace = $"change:{replacementIndex}:1";
					Assert.Equal(inline ? 2 : 1, adapter.GetPositionForItem("B"));
					Assert.Equal(inline ? new[] { move } : Array.Empty<string>(), observer.Events);
					await AssertEventually(() => !adapter.CollectionChangedDispatcher.HasPendingChanges &&
						carousel.Position == 4 && GetPlatformPosition(handler) == 4 && Equals(carousel.CurrentItem, items[4]));
					Assert.Equal(inline ? new[] { move, replace } : new[] { replace, move }, observer.Events);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(0, true)]
		[InlineData(3, false)]
		public async Task DisjointMoveAfterNonzeroCarouselPositionKeepsImmediateLookup(int replacementIndex, bool inline)
		{
			SetupBuilder();
			var items = new ObservableCollection<object> { "A", "B", "C", "D" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView,
				IsScrollAnimated = false,
				Position = 1,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => GetPlatformPosition(handler) == 1 && Equals(carousel.CurrentItem, "B"));
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				using var observer = new ReplacementObserver();
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Task.Run(() => items[replacementIndex] = "X").GetAwaiter().GetResult();
					items.Move(2, 3);

					const string move = "move:2:3:1";
					var replacement = $"change:{replacementIndex}:1";
					Assert.Equal(inline ? 3 : 2, adapter.GetPositionForItem("C"));
					Assert.Equal(inline ? new[] { move } : Array.Empty<string>(), observer.Events);
					Assert.Equal(1, carousel.Position);
					Assert.Equal("B", carousel.CurrentItem);
					await AssertEventually(() => !adapter.CollectionChangedDispatcher.HasPendingChanges);
					Assert.Equal(inline ? new[] { move, replacement } : new[] { replacement, move }, observer.Events);
					for (var i = 0; i < items.Count; i++)
						Assert.Equal(i, adapter.GetPositionForItem(items[i]));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		sealed class ReplacementObserver : RecyclerView.AdapterDataObserver
		{
			public List<string> Events { get; } = new();
			public override void OnChanged() => Events.Add("reset");
			public override void OnItemRangeChanged(int positionStart, int itemCount)
				=> Events.Add($"change:{positionStart}:{itemCount}");
			public override void OnItemRangeChanged(int positionStart, int itemCount, Java.Lang.Object payload)
				=> OnItemRangeChanged(positionStart, itemCount);
			public override void OnItemRangeInserted(int positionStart, int itemCount)
				=> Events.Add($"insert:{positionStart}:{itemCount}");
			public override void OnItemRangeRemoved(int positionStart, int itemCount)
				=> Events.Add($"remove:{positionStart}:{itemCount}");
			public override void OnItemRangeMoved(int fromPosition, int toPosition, int itemCount)
				=> Events.Add($"move:{fromPosition}:{toPosition}:{itemCount}");
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task RemovingLastLoopingItemResetsVirtualAdapterAndShowsEmptyView(bool clear)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A" };
			var emptyView = new Label { Text = "Nothing to show" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				ItemTemplate = new DataTemplate(() => new Label()),
				EmptyView = emptyView
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await AssertEventually(() => GetPlatformPosition(handler) >= 0 && Equals(carousel.CurrentItem, "A"));
				var adapter = recycler.GetAdapter();
				Assert.True(adapter.ItemCount > items.Count);
				using var observer = new ReplacementObserver();
				adapter.RegisterAdapterDataObserver(observer);

				try
				{
					if (clear)
						items.Clear();
					else
						items.RemoveAt(0);
					Assert.Equal(new[] { "reset" }, observer.Events);
					await AssertEventually(() => recycler.GetAdapter() is EmptyViewAdapter && emptyView.Handler is not null);
					Assert.Equal(new[] { "reset" }, observer.Events);
				}
				finally
				{
					if (!adapter.IsDisposed())
						adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(3, false)]
		[InlineData(4, false)]
		[InlineData(3, true)]
		public async Task PositionValidatesAgainstQueuedAppend(int position, bool loop)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = loop,
				ItemsUpdatingScrollMode = loop ? ItemsUpdatingScrollMode.KeepItemsInView : ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				await handler.PlatformView.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var originalAdapter = handler.PlatformView.GetAdapter();
				Task.Run(() => items[loop ? 0 : 2] = "replacement").GetAwaiter().GetResult();
				items.Add("D");
				if (!loop)
					Assert.Equal(3, handler.PlatformView.GetAdapter().ItemCount);

				if (position == 4)
				{
					Assert.Throws<IndexOutOfRangeException>(() => { carousel.Position = position; });
					carousel.Position = 0;
					return;
				}

				carousel.Position = position;
				await AssertEventually(() => carousel.Position == 3 &&
					Equals(carousel.CurrentItem, "D") && GetPlatformPosition(handler) % 4 == 3);
				if (loop)
					Assert.NotSame(originalAdapter, handler.PlatformView.GetAdapter());
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task PositionValidatesAgainstQueuedAppendBeforeFirstLayout(bool loop)
		{
			SetupBuilder();
			var items = new ObservableCollection<object> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = loop,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};
			var host = new ContentView();
			await CreateHandlerAndAddToWindow(host, async () =>
			{
				host.Content = carousel;
				var handler = Assert.IsType<CarouselViewHandler>(carousel.Handler);
				var recycler = Assert.IsType<MauiCarouselRecyclerView>(handler.PlatformView);
				Assert.True(recycler.IsAttachedToWindow);
				Assert.False(recycler.IsInitialized);
				carousel.Position = 2;
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
				AppContext.TryGetSwitch(switchName, out var originalValue);
				try
				{
					AppContext.SetSwitch(switchName, false);
					Task.Run(() => items[1] = "replacement").GetAwaiter().GetResult();
					items.Add("D");
					Assert.Equal(3, adapter.ItemsSource.Count);
					Assert.Equal(-1, adapter.GetPositionForItem("D"));
					carousel.Position = 3;
				}
				finally
				{
					AppContext.SetSwitch(switchName, originalValue);
				}

				await AssertEventually(() => recycler.IsInitialized &&
					carousel.Position == 3 && Equals(carousel.CurrentItem, "D") && GetPlatformPosition(handler) % items.Count == 3);
			});
		}

		[Theory]
		[InlineData(ScrollToMode.Element, false)]
		[InlineData(ScrollToMode.Element, false, true)]
		[InlineData(ScrollToMode.Position, false)]
		[InlineData(ScrollToMode.Position, true)]
		public async Task ScrollToWaitsForQueuedChangeBeforeFirstLayout(ScrollToMode mode, bool replaceTarget, bool targetAlreadyPresent = false)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CarouselView, AdapterTrackingCarouselHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));
			var items = new ObservableCollection<object> { "A", "B", "C" };
			var target = targetAlreadyPresent ? items[2] : new object();
			var targetIndex = targetAlreadyPresent ? 2 : replaceTarget ? 1 : 3;
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				CurrentItem = items[0],
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};
			var host = new ContentView();
			await CreateHandlerAndAddToWindow(host, async () =>
			{
				host.Content = carousel;
				var handler = Assert.IsType<AdapterTrackingCarouselHandler>(carousel.Handler);
				var recycler = Assert.IsType<AdapterTrackingCarouselRecyclerView>(handler.PlatformView);
				Assert.True(recycler.IsAttachedToWindow);
				Assert.False(recycler.IsInitialized);
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				carousel.ScrollToRequested += (_, args) =>
				{
					if (mode == ScrollToMode.Position
						? args.Mode == mode && args.Index == targetIndex
						: ReferenceEquals(args.Item, target))
						recycler.TrackedScrollRequest = args;
				};
				const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
				AppContext.TryGetSwitch(switchName, out var originalValue);
				try
				{
					AppContext.SetSwitch(switchName, false);
					Task.Run(() => items[1] = replaceTarget ? target : "replacement").GetAwaiter().GetResult();
					if (!replaceTarget)
						items.Add(targetAlreadyPresent ? "D" : target);
					Assert.Equal(3, adapter.ItemCount);
					Assert.Equal(targetAlreadyPresent ? targetIndex : -1, adapter.GetPositionForItem(target));
					if (mode == ScrollToMode.Position)
						carousel.ScrollTo(targetIndex, position: ScrollToPosition.Center, animate: false);
					else
						carousel.ScrollTo(target, position: ScrollToPosition.Center, animate: false);
					Assert.NotNull(recycler.TrackedScrollRequest);
					Assert.DoesNotContain(recycler.AppliedScrolls, scroll => scroll.Position == targetIndex);
					Assert.Equal(0, recycler.TrackedRequestHooks);
					Assert.Equal(0, recycler.TrackedPlatformScrolls);
				}
				finally
				{
					AppContext.SetSwitch(switchName, originalValue);
				}

				await AssertEventually(() => recycler.IsInitialized &&
					carousel.Position == targetIndex && ReferenceEquals(carousel.CurrentItem, target) && GetPlatformPosition(handler) == targetIndex);
				Assert.Equal(1, recycler.TrackedRequestHooks);
				Assert.Equal(1, recycler.TrackedPlatformScrolls);
			});
		}

		[Theory]
		[InlineData(ScrollToMode.Element, false)]
		[InlineData(ScrollToMode.Element, true)]
		[InlineData(ScrollToMode.Position, false)]
		[InlineData(ScrollToMode.Position, true)]
		public async Task LoopingScrollWaitsForQueuedAppendBeforeFirstGlobalLayout(ScrollToMode mode, bool targetAlreadyPresent)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CarouselView, AdapterTrackingCarouselHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));
			var items = new ObservableCollection<object> { "A", "B", "C" };
			var target = targetAlreadyPresent ? items[2] : new object();
			var targetIndex = targetAlreadyPresent ? 2 : 3;
			var carousel = new CarouselView
			{
				ItemsSource = items,
				CurrentItem = items[0],
				Loop = true,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};
			var host = new ContentView();
			await CreateHandlerAndAddToWindow(host, async () =>
			{
				var handler = CreateHandler<AdapterTrackingCarouselHandler>(carousel, host.Handler.MauiContext);
				var recycler = Assert.IsType<AdapterTrackingCarouselRecyclerView>(handler.PlatformView);
				carousel.ScrollToRequested += (_, args) =>
				{
					if (mode == ScrollToMode.Position
						? args.Mode == mode && args.Index == targetIndex
						: ReferenceEquals(args.Item, target))
						recycler.TrackedScrollRequest = args;
				};
				recycler.AfterLayout = () =>
				{
					Assert.False(recycler.IsInitialized);
					var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, false);
						Task.Run(() => items[1] = "replacement").GetAwaiter().GetResult();
						items.Add(targetAlreadyPresent ? new object() : target);
						Assert.Equal(targetAlreadyPresent ? targetIndex : -1, adapter.GetPositionForItem(target));
						if (mode == ScrollToMode.Position)
							carousel.ScrollTo(targetIndex, position: ScrollToPosition.Center, animate: false);
						else
							carousel.ScrollTo(target, position: ScrollToPosition.Center, animate: false);
						Assert.NotNull(recycler.TrackedScrollRequest);
						Assert.Equal(0, recycler.TrackedPlatformScrolls);
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}
				};

				host.Content = carousel;
				Assert.Same(handler, carousel.Handler);
				await AssertEventually(() => recycler.IsInitialized && carousel.Position == targetIndex &&
					ReferenceEquals(carousel.CurrentItem, target) && GetPlatformPosition(handler) % items.Count == targetIndex);
				Assert.Null(recycler.AfterLayout);
				Assert.Equal(1, recycler.TrackedPlatformScrolls);
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		[InlineData(true, true)]
		public async Task LoopingPositionScrollsBeforeFirstGlobalLayout(bool useItemTemplate, bool layoutAtOrigin = false)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CarouselView, AdapterTrackingCarouselHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));
			var items = new ObservableCollection<object> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				IsScrollAnimated = false,
				ItemTemplate = useItemTemplate ? new DataTemplate(() => new Label()) : null
			};
			var host = new ContentView();
			await CreateHandlerAndAddToWindow(host, async () =>
			{
				var handler = useItemTemplate
					? CreateHandler<AdapterTrackingCarouselHandler>(carousel, host.Handler.MauiContext)
					: CreateHandler<TextCellTrackingCarouselHandler>(carousel, host.Handler.MauiContext);
				var recycler = Assert.IsType<AdapterTrackingCarouselRecyclerView>(handler.PlatformView);
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				var layoutManager = Assert.IsAssignableFrom<LinearLayoutManager>(recycler.GetLayoutManager());
				if (layoutAtOrigin)
					layoutManager.ScrollToPositionWithOffset(0, 0);

				recycler.AfterLayout = () =>
				{
					Assert.False(recycler.IsInitialized);
					Assert.False(adapter.CollectionChangedDispatcher.HasPendingChanges);
					if (layoutAtOrigin)
						Assert.Equal(0, layoutManager.FindFirstCompletelyVisibleItemPosition());
					if (useItemTemplate)
						Assert.Equal("A", (recycler.GetCenteredView() as ItemContentView)?.View is Label label ? label.BindingContext : null);
					else
						Assert.Equal("A", Assert.IsAssignableFrom<TextView>(recycler.GetCenteredView()).Text);
					carousel.Position = 2;
					Assert.Contains(recycler.AppliedScrolls, scroll => scroll.Index == 2);
				};

				host.Content = carousel;
				Assert.Same(handler, carousel.Handler);
				await AssertEventually(() => recycler.IsInitialized && (useItemTemplate
					? (recycler.GetCenteredView() as ItemContentView)?.View is Label label && Equals(label.BindingContext, items[2])
					: recycler.GetCenteredView() is TextView { Text: "C" }));
				Assert.Null(recycler.AfterLayout);
				Assert.Equal(2, carousel.Position);
				Assert.Same(items[2], carousel.CurrentItem);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(false, false, false, true)]
		[InlineData(true, true)]
		[InlineData(true, false, true)]
		[InlineData(true, false, false, false, true)]
		public async Task IndexedStartupScrollTracksYoungerPrependBeforeFirstLayout(bool prependAfterDrain, bool removeTarget = false,
			bool prependWithReset = false, bool rebuild = false, bool prependInScrollHook = false)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CarouselView, AdapterTrackingCarouselHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));
			var items = new LoopingReplayItems { "A", "B", "C" };
			const string target = "D";
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = rebuild,
				CurrentItem = items[0],
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};
			var host = new ContentView();
			await CreateHandlerAndAddToWindow(host, async () =>
			{
				var handler = CreateHandler<AdapterTrackingCarouselHandler>(carousel, host.Handler.MauiContext);
				var recycler = Assert.IsType<AdapterTrackingCarouselRecyclerView>(handler.PlatformView);
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
				AppContext.TryGetSwitch(switchName, out var originalValue);
				try
				{
					AppContext.SetSwitch(switchName, false);
					Task.Run(() => items[rebuild ? 0 : 1] = "R").GetAwaiter().GetResult();
					items.Add(target);
					Assert.Equal(-1, adapter.GetPositionForItem(target));
					carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: false);
					if (!prependAfterDrain)
						items.Insert(0, "X");
				}
				finally
				{
					AppContext.SetSwitch(switchName, originalValue);
				}

				await AssertEventually(() => recycler.GetAdapter() is ItemsViewAdapter<CarouselView, IItemsViewSource> current &&
					!current.CollectionChangedDispatcher.HasPendingChanges &&
					(!rebuild || !ReferenceEquals(adapter, current)) &&
					current.GetPositionForItem(target) == (prependAfterDrain ? 3 : 4));
				Assert.False(recycler.IsInitialized);
				int positionAfterHookEdit = -1;
				if (prependInScrollHook)
				{
					recycler.ScrollApplied = _ =>
					{
						items.Insert(0, "X");
						positionAfterHookEdit = adapter.GetPositionForItem(target);
					};
				}
				else if (prependWithReset)
					items.PrependWithReset("X");
				else if (prependAfterDrain)
					items.Insert(0, "X");
				if (removeTarget)
					items.RemoveAt(4);

				host.Content = carousel;
				Assert.Same(handler, carousel.Handler);
				await AssertEventually(() => recycler.IsInitialized &&
					(removeTarget || (carousel.Position == 4 && ReferenceEquals(carousel.CurrentItem, target) &&
						GetPlatformPosition(handler) % items.Count == 4)));
				if (prependInScrollHook)
				{
					Assert.Equal(3, positionAfterHookEdit);
					Assert.Contains((3, 3), recycler.AppliedScrolls);
				}
				else
					Assert.DoesNotContain(recycler.AppliedScrolls, scroll => scroll.Index == 3);
				if (!removeTarget)
					Assert.Contains(recycler.AppliedScrolls, scroll => scroll.Index == 4 && scroll.Position % items.Count == 4);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CurrentItemWaitsForQueuedAppendAcrossDrainBatchesBeforeFirstLayout(bool loop)
		{
			SetupBuilder();
			var items = new ObservableCollection<object> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = loop,
				CurrentItem = items[0],
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};
			var host = new ContentView();
			await CreateHandlerAndAddToWindow(host, async () =>
			{
				host.Content = carousel;
				var handler = Assert.IsType<CarouselViewHandler>(carousel.Handler);
				var recycler = Assert.IsType<MauiCarouselRecyclerView>(handler.PlatformView);
				Assert.True(recycler.IsAttachedToWindow);
				Assert.False(recycler.IsInitialized);
				if (loop)
				{
					carousel.Position = 2;
					carousel.Position = 0;
				}
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
				AppContext.TryGetSwitch(switchName, out var originalValue);
				try
				{
					AppContext.SetSwitch(switchName, false);
					Task.Run(() =>
					{
						for (var i = 0; i < 65; i++)
							items[1] = i.ToString();
					}).GetAwaiter().GetResult();
					items.Add("D");
				}
				finally
				{
					AppContext.SetSwitch(switchName, originalValue);
				}
				Assert.Equal(3, adapter.ItemsSource.Count);
				Assert.Equal(-1, adapter.GetPositionForItem("D"));
				var selections = new List<object>();
				carousel.CurrentItemChanged += (_, args) => selections.Add(args.CurrentItem);
				carousel.CurrentItem = "D";

				await AssertEventually(() => recycler.IsInitialized && carousel.Position == 3 &&
					Equals(carousel.CurrentItem, "D") && GetPlatformPosition(handler) % items.Count == 3);
				Assert.DoesNotContain(selections, item => !Equals(item, "D"));
				var currentAdapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				Assert.Equal(4, currentAdapter.ItemsSource.Count);
				Assert.Equal(3, currentAdapter.GetPositionForItem("D"));
			});
		}

		[Fact]
		public async Task PositionSelectsFromSnapshotAfterQueuedPrepend()
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				await handler.PlatformView.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				Task.Run(() => items[2] = "replacement").GetAwaiter().GetResult();
				items.Insert(0, "X");
				Assert.Equal(3, handler.PlatformView.GetAdapter().ItemCount);
				carousel.Position = 1;
				await AssertEventually(() => carousel.Position == 1 &&
					Equals(carousel.CurrentItem, "A") && GetPlatformPosition(handler) == 1);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task QueuedSelectionKeepsSelectedItemThroughLaterPrepend(bool fromObserver, bool selectByItem)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CarouselView, InsertionObservingCarouselHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<InsertionObservingCarouselHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var requestedPositions = new List<int>();
				carousel.ScrollToRequested += (_, args) => requestedPositions.Add(args.Index);

				Task.Run(() => items[1] = "replacement").GetAwaiter().GetResult();
				items.Add("D");
				if (selectByItem)
					carousel.CurrentItem = "D";
				else
					carousel.Position = 3;
				if (fromObserver)
					handler.OnNextInsertion = () => items.Insert(0, "X");
				else
					items.Insert(0, "X");
				Assert.Equal(3, recycler.GetAdapter().ItemCount);

				await AssertEventually(() => recycler.GetAdapter().ItemCount == 5 &&
					carousel.Position == 4 && Equals(carousel.CurrentItem, "D") && GetPlatformPosition(handler) == 4);
				Assert.Contains(3, requestedPositions);
			});
		}

		sealed class InsertionObservingCarouselHandler : CarouselViewHandler
		{
			InsertionObserver _observer;
			RecyclerView.Adapter _observedAdapter;
			public Action OnNextInsertion { get => _observer.Callback; set => _observer.Callback = value; }

			protected override ItemsViewAdapter<CarouselView, IItemsViewSource> CreateAdapter()
			{
				StopObserving();
				var adapter = base.CreateAdapter();
				_observer = new InsertionObserver();
				_observedAdapter = adapter;
				adapter.RegisterAdapterDataObserver(_observer);
				return adapter;
			}

			protected override void DisconnectHandler(RecyclerView platformView)
			{
				StopObserving();
				base.DisconnectHandler(platformView);
			}

			void StopObserving()
			{
				if (_observer == null)
					return;
				if (!_observedAdapter.IsDisposed())
					_observedAdapter.UnregisterAdapterDataObserver(_observer);
				_observer.Dispose();
				_observer = null;
				_observedAdapter = null;
			}

			sealed class InsertionObserver : RecyclerView.AdapterDataObserver
			{
				public Action Callback { get; set; }

				public override void OnItemRangeInserted(int positionStart, int itemCount)
				{
					var callback = Callback;
					Callback = null;
					callback?.Invoke();
				}
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SelectionReplaySurvivesOlderReplacementCallbacksBetweenDrainBatches(bool selectByPosition)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var observedSelections = new List<object>();
				carousel.CurrentItemChanged += (_, args) => observedSelections.Add(args.CurrentItem);
				var layout = new ScrollRecordingLayoutManager(recycler.Context);
				recycler.SetLayoutManager(layout);
				var adapter = recycler.GetAdapter();
				Task.Run(() =>
				{
					for (int i = 0; i < 65; i++)
						items[1] = i.ToString();
				}).GetAwaiter().GetResult();
				items.Add("D");
				Assert.Equal(3, adapter.ItemCount);
				if (selectByPosition)
					carousel.Position = 3;
				else
					carousel.CurrentItem = "D";

				await AssertEventually(() => adapter.ItemCount == 4 && carousel.Position == 3 &&
					Equals(carousel.CurrentItem, "D") && GetPlatformPosition(handler) == 3);
				Assert.Contains(3, layout.Targets);
				Assert.DoesNotContain(null, observedSelections);
			});
		}

		[Theory]
		[InlineData(false, false, false, false)]
		[InlineData(false, true, false, false)]
		[InlineData(false, false, true, false)]
		[InlineData(true, false, false, false)]
		[InlineData(true, true, false, false)]
		[InlineData(true, false, true, false)]
		[InlineData(true, false, false, true)]
		[InlineData(true, false, false, false, true)]
		[InlineData(false, false, false, false, false, true)]
		[InlineData(false, false, false, true, false, true)]
		[InlineData(false, false, false, false, true, true)]
		public async Task SelectionReplayAcrossYoungerDrainBatches(bool selectByPosition, bool removeSelection, bool supersedeSelection,
			bool shiftDuplicateSelection, bool loop = false, bool scrollTo = false)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CarouselView, InsertionObservingCarouselHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));
			var items = new ObservableCollection<string> { "A", "B", shiftDuplicateSelection ? "D" : "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = loop,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<InsertionObservingCarouselHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				int positionAtSupersession = -1;
				handler.OnNextInsertion = () =>
				{
					if (removeSelection)
						items.RemoveAt(3);
					if (shiftDuplicateSelection)
						items.Insert(0, "prefix");
					for (int i = 0; i < 65; i++)
						items.Add($"tail{i}");
					if (supersedeSelection)
						carousel.Dispatcher.Dispatch(() =>
						{
							positionAtSupersession = carousel.Position;
							carousel.CurrentItem = "replacement";
						});
				};
				Task.Run(() => items[1] = "replacement").GetAwaiter().GetResult();
				items.Add("D");
				Assert.Equal(3, adapter.ItemsSource.Count);
				if (scrollTo)
					carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: false);
				else if (selectByPosition)
					carousel.Position = 3;
				else
					carousel.CurrentItem = "D";

				var expectedPosition = removeSelection ? 0 : supersedeSelection ? 1 : shiftDuplicateSelection ? 4 : 3;
				var expectedItem = removeSelection ? "A" : supersedeSelection ? "replacement" : "D";
				var expectedCount = shiftDuplicateSelection ? 70 : removeSelection ? 68 : 69;
				await AssertEventually(() => adapter.ItemsSource.Count == expectedCount &&
					(!loop || !adapter.CollectionChangedDispatcher.HasPendingChanges) &&
					carousel.Position == expectedPosition && Equals(carousel.CurrentItem, expectedItem) &&
					GetPlatformPosition(handler) is var platformPosition && platformPosition >= 0 &&
					(loop ? platformPosition % expectedCount : platformPosition) == expectedPosition);
				if (supersedeSelection)
					Assert.Equal(3, positionAtSupersession);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task PositionRedirectOverridesQueuedCurrentItemReplay(bool isScrolling)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var layout = new ScrollRecordingLayoutManager(recycler.Context);
				recycler.SetLayoutManager(layout);
				var redirected = false;
				carousel.PositionChanged += (_, args) =>
				{
					if (!redirected && args.CurrentPosition == 3)
					{
						redirected = true;
						carousel.IsScrolling = isScrolling;
						carousel.Position = 1;
					}
				};

				Task.Run(() => items[2] = "replacement").GetAwaiter().GetResult();
				items.Add("D");
				carousel.CurrentItem = "D";

				await AssertEventually(() => redirected && carousel.Position == 1 &&
					Equals(carousel.CurrentItem, "B") && GetPlatformPosition(handler) == 1);
				Assert.Contains(1, layout.Targets);
				Assert.DoesNotContain(3, layout.Targets);
			});
		}

		[Theory]
		[InlineData(false, false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		public async Task QueuedSelectionUsesItsReplaySnapshot(bool removeEarlierItem, bool selectByPosition, ItemsUpdatingScrollMode updatingMode)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = updatingMode,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var layout = new ScrollRecordingLayoutManager(recycler.Context);
				recycler.SetLayoutManager(layout);
				var positions = new List<(int Position, int ItemCount)>();
				carousel.PositionChanged += (_, args) => positions.Add((args.CurrentPosition, recycler.GetAdapter().ItemCount));

				Task.Run(() => items[1] = "replacement").GetAwaiter().GetResult();
				items.Add("D");
				if (selectByPosition)
					carousel.Position = 3;
				else
					carousel.CurrentItem = "D";
				if (removeEarlierItem)
					items.RemoveAt(0);
				else
					items.Insert(0, "X");
				Assert.Equal(3, recycler.GetAdapter().ItemCount);

				await AssertEventually(() => layout.Targets.Contains(3) && recycler.GetAdapter().ItemCount == items.Count);
				if (!selectByPosition)
					Assert.Contains((3, 4), positions);
				var expectedPosition = removeEarlierItem ? 2 : 4;
				await AssertEventually(() => carousel.Position == expectedPosition &&
					Equals(carousel.CurrentItem, "D") && GetPlatformPosition(handler) == expectedPosition);
				if (removeEarlierItem)
					Assert.Contains(expectedPosition, layout.Targets);
			});
		}

		[Theory]
		[InlineData(false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepItemsInView)]
		public async Task QueuedLoopingSelectionFollowsEarlierRemovalOnExistingAdapter(bool selectByItem, ItemsUpdatingScrollMode scrollMode)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				ItemsUpdatingScrollMode = scrollMode,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A") && GetPlatformPosition(handler) >= 0);
				var adapter = recycler.GetAdapter();
				Task.Run(() => items[1] = "replacement").GetAwaiter().GetResult();
				items.Add("D");
				if (selectByItem)
					carousel.CurrentItem = "D";
				else
					carousel.Position = 3;
				items.RemoveAt(0);

				await AssertEventually(() =>
					carousel.Position == 2 && Equals(carousel.CurrentItem, "D") && GetPlatformPosition(handler) % items.Count == 2 &&
					recycler.FindChildViewUnder(recycler.Width / 2f, recycler.Height / 2f) is ItemContentView { View: Label { Text: "D" } },
					message: "The queued selection did not center the remapped occurrence of D on the existing adapter.");
				Assert.Same(adapter, recycler.GetAdapter());
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepScrollOffset, false)]
		[InlineData(false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		public async Task NonloopingAppendSwitchControlsImmediatePositionLookup(bool synchronous,
			ItemsUpdatingScrollMode scrollMode = ItemsUpdatingScrollMode.KeepScrollOffset, bool selectTail = true)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = scrollMode,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label { WidthRequest = 100 })
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				if (scrollMode == ItemsUpdatingScrollMode.KeepLastItemInView)
				{
					carousel.Position = 2;
					await AssertEventually(() => Equals(carousel.CurrentItem, "C") && GetPlatformPosition(handler) == 2);
				}
				else
					await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				using var observer = new ReplacementObserver();
				adapter.RegisterAdapterDataObserver(observer);
				const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
				AppContext.TryGetSwitch(switchName, out var originalValue);
				try
				{
					Task.Run(() => items[1] = "replacement").GetAwaiter().GetResult();
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						items.Add("D");
						Assert.Equal(synchronous ? 4 : 3, adapter.ItemCount);
						Assert.Equal(synchronous ? 3 : -1, adapter.GetPositionForItem("D"));
						Assert.Equal(synchronous ? new[] { "insert:3:1" } : Array.Empty<string>(), observer.Events);
						if (scrollMode == ItemsUpdatingScrollMode.KeepScrollOffset)
							carousel.Position = selectTail ? adapter.ItemCount - 1 : adapter.GetPositionForItem("B");
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}

					var expectedPosition = !selectTail ? 1 :
						synchronous || scrollMode == ItemsUpdatingScrollMode.KeepLastItemInView ? 3 : 2;
					await AssertEventually(() => observer.Events.Count >= 2 && adapter.ItemCount == 4 &&
						carousel.Position == expectedPosition && Equals(carousel.CurrentItem, items[expectedPosition]) &&
						GetPlatformPosition(handler) == expectedPosition,
						message: "The position requested using the immediate adapter lookup did not reach the native carousel.");
					Assert.Equal(synchronous ? new[] { "insert:3:1", "change:1:1" } :
						new[] { "change:1:1", "insert:3:1" }, observer.Events);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepItemsInView, 1)]
		[InlineData(false, ItemsUpdatingScrollMode.KeepLastItemInView, 2)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepLastItemInView, 2)]
		[InlineData(true, ItemsUpdatingScrollMode.KeepLastItemInView, 2, true)]
		public async Task LoopingAppendSwitchControlsImmediatePositionLookup(bool synchronous, ItemsUpdatingScrollMode scrollMode,
			int initialPosition = 0, bool replacesCurrentItem = false)
		{
			SetupBuilder();
			var items = new ObservableCollection<object> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				ItemsUpdatingScrollMode = scrollMode,
				IsScrollAnimated = false,
				CurrentItem = items[initialPosition],
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = Assert.IsType<MauiCarouselRecyclerView>(handler.PlatformView);
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => recycler.IsInitialized && carousel.Position == initialPosition &&
					Equals(carousel.CurrentItem, items[initialPosition]) && GetPlatformPosition(handler) > 0 &&
					GetPlatformPosition(handler) % items.Count == initialPosition && recycler.ScrollState == RecyclerView.ScrollStateIdle);
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				using var observer = new ReplacementObserver();
				adapter.RegisterAdapterDataObserver(observer);
				const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
				AppContext.TryGetSwitch(switchName, out var originalValue);
				var keepLast = scrollMode == ItemsUpdatingScrollMode.KeepLastItemInView;
				var inline = synchronous && (keepLast ? !replacesCurrentItem : initialPosition == 0);
				var replacementPosition = replacesCurrentItem ? initialPosition : keepLast ? 1 : initialPosition + 1;
				var finalPosition = keepLast ? 3 : 0;
				try
				{
					Task.Run(() => items[replacementPosition] = "replacement").GetAwaiter().GetResult();
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						items.Add("D");
						Assert.Equal(inline ? 3 : -1, adapter.GetPositionForItem("D"));
						Assert.Equal(inline ? new[] { "insert:3:1" } : Array.Empty<string>(), observer.Events);
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}

					await AssertEventually(() => !adapter.CollectionChangedDispatcher.HasPendingChanges &&
						carousel.Position == finalPosition && Equals(carousel.CurrentItem, items[finalPosition]) &&
						GetPlatformPosition(handler) > 0 && GetPlatformPosition(handler) % items.Count == finalPosition);
					Assert.Same(adapter, recycler.GetAdapter());
					var insertion = observer.Events.IndexOf("insert:3:1");
					var replacement = observer.Events.IndexOf($"change:{replacementPosition}:1");
					Assert.True(insertion >= 0 && replacement >= 0);
					Assert.Equal(inline, insertion < replacement);
					Assert.Equal(replacementPosition, adapter.GetPositionForItem("replacement"));
					Assert.Equal(3, adapter.GetPositionForItem("D"));
				}
				finally
				{
					if (!adapter.IsDisposed())
						adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task NonloopingKeepLastAppendSwitchWorksBeforeFirstLayout(bool synchronous)
		{
			SetupBuilder();
			var items = new ObservableCollection<object> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};
			return InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<CarouselViewHandler>(carousel);
				var recycler = Assert.IsType<MauiCarouselRecyclerView>(handler.PlatformView);
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				using var observer = new ReplacementObserver();
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Assert.False(recycler.IsAttachedToWindow);
					Assert.False(recycler.IsInitialized);
					const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
					AppContext.TryGetSwitch(switchName, out var originalValue);
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						Task.Run(() => items[1] = "replacement").GetAwaiter().GetResult();
						items.Add("D");
						Assert.Equal(synchronous ? 4 : 3, adapter.ItemCount);
						Assert.Equal(synchronous ? 3 : -1, adapter.GetPositionForItem("D"));
						Assert.Equal(synchronous ? new[] { "insert:3:1" } : Array.Empty<string>(), observer.Events);
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}

					await AssertEventually(() => observer.Events.Count == 2 && !adapter.CollectionChangedDispatcher.HasPendingChanges);
					Assert.Equal(synchronous ? new[] { "insert:3:1", "change:1:1" } :
						new[] { "change:1:1", "insert:3:1" }, observer.Events);
					Assert.Equal(4, adapter.ItemCount);
					Assert.Equal(1, adapter.GetPositionForItem("replacement"));
					Assert.Equal(3, adapter.GetPositionForItem("D"));
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(0, 1, false, false)]
		[InlineData(0, 1, true, true)]
		[InlineData(1, 2, true, false)]
		[InlineData(3, 4, false, false)]
		[InlineData(3, 4, true, true)]
		[InlineData(0, 1, false, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(0, 1, true, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(1, 2, true, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(1, 2, false, false, ItemsUpdatingScrollMode.KeepItemsInView, 0)]
		[InlineData(1, 2, true, true, ItemsUpdatingScrollMode.KeepItemsInView, 0)]
		[InlineData(0, 1, false, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(0, 1, true, true, ItemsUpdatingScrollMode.KeepLastItemInView)]
		[InlineData(3, 4, true, false, ItemsUpdatingScrollMode.KeepLastItemInView)]
		public async Task NonloopingTailAppendSwitchOvertakesMoveDisjointFromSelection(int from, int to, bool synchronous, bool inline,
			ItemsUpdatingScrollMode scrollMode = ItemsUpdatingScrollMode.KeepScrollOffset, int selectedPosition = 2)
		{
			SetupBuilder();
			var items = new ObservableCollection<object> { "A", "B", "C", "D", "E" };
			var startPosition = scrollMode == ItemsUpdatingScrollMode.KeepLastItemInView ? items.Count - 1 : selectedPosition;
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				Position = startPosition,
				CurrentItem = items[startPosition],
				ItemsUpdatingScrollMode = scrollMode,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => GetPlatformPosition(handler) == startPosition && Equals(carousel.CurrentItem, items[startPosition]));
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				using var observer = new ReplacementObserver();
				adapter.RegisterAdapterDataObserver(observer);
				const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
				AppContext.TryGetSwitch(switchName, out var originalValue);
				try
				{
					Task.Run(() => items.Move(from, to)).GetAwaiter().GetResult();
					try
					{
						AppContext.SetSwitch(switchName, synchronous);
						items.Add("F");
						Assert.Equal(inline ? 6 : 5, adapter.ItemCount);
						Assert.Equal(inline ? 5 : -1, adapter.GetPositionForItem("F"));
						Assert.Equal(inline ? new[] { "insert:5:1" } : Array.Empty<string>(), observer.Events);
					}
					finally
					{
						AppContext.SetSwitch(switchName, originalValue);
					}

					await AssertEventually(() => observer.Events.Count >= 2);
					var move = $"move:{from}:{to}:1";
					Assert.Equal(inline ? new[] { "insert:5:1", move } : new[] { move, "insert:5:1" }, observer.Events);
					Assert.Equal(items.Count, adapter.ItemCount);
					for (var i = 0; i < items.Count; i++)
						Assert.Equal(i, adapter.GetPositionForItem(items[i]));
					if (to < startPosition || scrollMode == ItemsUpdatingScrollMode.KeepLastItemInView ||
						Math.Min(from, to) > startPosition)
					{
						var expectedPosition = scrollMode switch
						{
							ItemsUpdatingScrollMode.KeepItemsInView => 0,
							ItemsUpdatingScrollMode.KeepLastItemInView => items.Count - 1,
							_ => startPosition
						};
						await AssertEventually(() => carousel.Position == expectedPosition && GetPlatformPosition(handler) == expectedPosition &&
							Equals(carousel.CurrentItem, items[expectedPosition]));
					}
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		[Theory]
		[InlineData(ItemsUpdatingScrollMode.KeepScrollOffset, 3, 0, 0)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 3, 0, 0)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, 2, 3, 1)]
		public async Task NewScrollSupersedesQueuedSelectionCorrection(ItemsUpdatingScrollMode scrollMode,
			int selectionIndex, int removedIndex, int jumpIndex)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = scrollMode,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A") && GetPlatformPosition(handler) == 0);
				var adapter = recycler.GetAdapter();
				var layout = new ScrollRecordingLayoutManager(recycler.Context);
				recycler.SetLayoutManager(layout);
				using var observer = new RemovalObserver(() => carousel.ScrollTo(jumpIndex, position: ScrollToPosition.Center, animate: false));
				adapter.RegisterAdapterDataObserver(observer);
				try
				{
					Task.Run(() => items[1] = "replacement").GetAwaiter().GetResult();
					items.Add("D");
					carousel.CurrentItem = items[selectionIndex];
					items.RemoveAt(removedIndex);

					await AssertEventually(() => layout.Targets.IndexOf(selectionIndex) >= 0 &&
						layout.Targets.LastIndexOf(jumpIndex) > layout.Targets.IndexOf(selectionIndex) &&
						carousel.Position == jumpIndex && Equals(carousel.CurrentItem, items[jumpIndex]) &&
						GetPlatformPosition(handler) == jumpIndex,
						message: "The removal observer's newer jump did not supersede the replayed selection.");
					if (removedIndex < selectionIndex)
						Assert.DoesNotContain(selectionIndex - 1, layout.Targets);
				}
				finally
				{
					adapter.UnregisterAdapterDataObserver(observer);
				}
			});
		}

		sealed class RemovalObserver(Action onRemoval) : RecyclerView.AdapterDataObserver
		{
			public override void OnItemRangeRemoved(int positionStart, int itemCount) => onRemoval();
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task QueuedCurrentItemScrollsBeforePositionChangedMutatesItems(bool removeEarlierItem)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var adapter = recycler.GetAdapter();
				var scrolls = new List<(int Position, int Count)>();
				recycler.SetLayoutManager(new ScrollRecordingLayoutManager(recycler.Context,
					position => scrolls.Add((position, adapter.ItemCount))));
				var countAfterMutation = 0;
				carousel.PositionChanged += (_, args) =>
				{
					if (args.CurrentPosition == 3 && countAfterMutation == 0)
					{
						if (removeEarlierItem)
							items.RemoveAt(0);
						else
							items.Insert(0, "X");
						countAfterMutation = adapter.ItemCount;
					}
				};

				Task.Run(() => items[1] = "replacement").GetAwaiter().GetResult();
				items.Add("D");
				carousel.CurrentItem = "D";

				var expectedPosition = removeEarlierItem ? 2 : 4;
				await AssertEventually(() => carousel.Position == expectedPosition &&
					Equals(carousel.CurrentItem, "D") && GetPlatformPosition(handler) == expectedPosition);
				Assert.Equal(4, countAfterMutation);
				Assert.Contains((3, 4), scrolls);
				if (removeEarlierItem)
					Assert.Contains((expectedPosition, items.Count), scrolls);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task RebuiltLoopingCarouselKeepsCurrentItemWhenPositionChangedRemovesEarlierItem(bool queueRemoval)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A") && GetPlatformPosition(handler) >= 0);
				var originalAdapter = recycler.GetAdapter();
				var removed = false;
				carousel.PositionChanged += (_, args) =>
				{
					if (args.CurrentPosition == 2 && !removed)
					{
						removed = true;
						if (queueRemoval)
							Task.Run(() => items[1] = "X").GetAwaiter().GetResult();
						items.RemoveAt(0);
					}
				};

				Task.Run(() => items.RemoveAt(0)).GetAwaiter().GetResult();
				items.Add("D");
				carousel.CurrentItem = "D";

				await AssertEventually(() =>
				{
					var cell = recycler.FindChildViewUnder(recycler.Width / 2f, recycler.Height / 2f) as ItemContentView;
					return removed && carousel.Position == 1 && Equals(carousel.CurrentItem, "D") &&
						GetPlatformPosition(handler) % items.Count == 1 && (cell?.View as Label)?.Text == "D";
				});
				Assert.NotSame(originalAdapter, recycler.GetAdapter());
				Assert.Equal(new[] { queueRemoval ? "X" : "C", "D" }, items);
			});
		}

		[Fact]
		public async Task QueuedCurrentItemFollowsRemovalDuringPositionCorrection()
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var layout = new ScrollRecordingLayoutManager(recycler.Context);
				recycler.SetLayoutManager(layout);
				var removed = false;
				carousel.PositionChanged += (_, args) =>
				{
					if (args.CurrentPosition == 4 && !removed)
					{
						removed = true;
						items.RemoveAt(0);
					}
				};

				Task.Run(() => items[1] = "replacement").GetAwaiter().GetResult();
				items.Add("D");
				carousel.CurrentItem = "D";
				items.Insert(0, "X");

				await AssertEventually(() =>
				{
					var cell = recycler.FindChildViewUnder(recycler.Width / 2f, recycler.Height / 2f) as ItemContentView;
					return removed && carousel.Position == 3 && Equals(carousel.CurrentItem, "D") &&
						GetPlatformPosition(handler) == 3 && (cell?.View as Label)?.Text == "D";
				});
				var correction = layout.Targets.IndexOf(4);
				Assert.True(correction >= 0 && layout.Targets.LastIndexOf(3) > correction);
				Assert.Equal(new[] { "A", "replacement", "C", "D" }, items);
			});
		}

		[Theory]
		[InlineData(false, false, false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, false, false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(false, true, false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, true, false, false, false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(false, false, true, false, false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(true, false, true, false, false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		[InlineData(false, false, true, true, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, false, false, true, false, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, false, false, true, true, ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(false, false, false, true, false, ItemsUpdatingScrollMode.KeepScrollOffset)]
		public async Task QueuedScrollRunsBeforeYoungerObserverMutation(
			bool removeEarlierItem, bool repeatedTarget, bool scrollToItem, bool removeAfterTarget, bool setPosition,
			ItemsUpdatingScrollMode scrollMode)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CarouselView, InsertionObservingCarouselHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));
			var items = new ObservableCollection<string> { "A", "B", repeatedTarget ? "D" : "C" };
			if (setPosition)
				items.Add("F");
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = scrollMode,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<InsertionObservingCarouselHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var adapter = recycler.GetAdapter();
				var scrolls = new List<(int Position, int Count)>();
				recycler.SetLayoutManager(new ScrollRecordingLayoutManager(recycler.Context,
					position => scrolls.Add((position, adapter.ItemCount))));
				var mutated = false;
				handler.OnNextInsertion = () =>
				{
					if (removeAfterTarget)
						items.RemoveAt(setPosition ? 3 : 4);
					else if (removeEarlierItem)
						items.RemoveAt(0);
					else
						items.Insert(0, "X");
					mutated = true;
				};

				Task.Run(() => items[1] = "replacement").GetAwaiter().GetResult();
				items.Add("D");
				if (scrollToItem || removeAfterTarget)
				{
					// Keep the observer's edit queued until after the deferred scroll.
					items.Add("E");
				}
				if (setPosition)
					carousel.Position = 2;
				else if (scrollToItem)
					carousel.ScrollTo("D", position: ScrollToPosition.Center, animate: false);
				else
					carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: false);

				var expectedPosition = setPosition ? 2 : removeAfterTarget ? 3 : removeEarlierItem ? 2 : 4;
				await AssertEventually(() => mutated && adapter.ItemCount == items.Count &&
					carousel.Position == expectedPosition && Equals(carousel.CurrentItem, setPosition ? "C" : "D") &&
					GetPlatformPosition(handler) == expectedPosition);
				Assert.Contains(setPosition ? (2, 6) : (3, scrollToItem || removeAfterTarget ? 5 : 4), scrolls);
				if (removeAfterTarget)
					Assert.DoesNotContain(scrolls, jump => jump.Count == items.Count && jump.Position != expectedPosition);
				else
					Assert.Contains((expectedPosition, items.Count), scrolls);
			});
		}

		[Fact]
		public Task NonloopingCurrentItemReplaySurvivesYoungerReset() => VerifyNonloopingReplayAcrossReset(false);

		[Fact]
		public Task NonloopingScrollReplaySurvivesYoungerReset() => VerifyNonloopingReplayAcrossReset(true);

		async Task VerifyNonloopingReplayAcrossReset(bool scrollTo)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CarouselView, InsertionObservingCarouselHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));
			var items = new LoopingReplayItems { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<InsertionObservingCarouselHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var adapter = recycler.GetAdapter();
				var jumps = new List<(int Position, int Count)>();
				recycler.SetLayoutManager(new ScrollRecordingLayoutManager(recycler.Context,
					position => jumps.Add((position, adapter.ItemCount))));
				handler.OnNextInsertion = () => items.PrependWithReset("X");

				Task.Run(() => items[1] = "R").GetAwaiter().GetResult();
				items.Add("D");
				Assert.Equal(3, adapter.ItemCount);
				if (scrollTo)
					carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: false);
				else
					carousel.CurrentItem = "D";

				await AssertEventually(() => adapter.ItemCount == 5 && carousel.Position == 4 &&
					Equals(carousel.CurrentItem, "D") && GetPlatformPosition(handler) == 4);
				Assert.Contains((3, 4), jumps);
				Assert.Contains((4, 5), jumps);
			});
		}

		[Fact]
		public async Task QueuedLoopingScrollKeepsUnchangedTargetAfterYoungerMove()
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());

				Task.Run(() => items[1] = "R").GetAwaiter().GetResult();
				items.Add("D");
				carousel.ScrollTo("D", position: ScrollToPosition.Center, animate: false);
				items.Move(1, 2);

				await AssertEventually(() =>
				{
					var cell = recycler.FindChildViewUnder(recycler.Width / 2f, recycler.Height / 2f) as ItemContentView;
					return !adapter.CollectionChangedDispatcher.HasPendingChanges &&
						adapter.ItemsSource.Count == 4 && Equals(adapter.ItemsSource.GetItem(2), "R") &&
						cell?.View is Label { Text: "D" } &&
						carousel.Position == 3 && Equals(carousel.CurrentItem, "D");
				});
				Assert.Same(adapter, recycler.GetAdapter());
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ScrollToIndexReportsTheCenteredOccurrenceOfADuplicateItem(bool loop)
		{
			SetupBuilder();
			var carousel = new CarouselView
			{
				ItemsSource = new ObservableCollection<string> { "A", "B", "B" },
				Loop = loop,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = Assert.IsAssignableFrom<MauiCarouselRecyclerView>(handler.PlatformView);
				await AssertEventually(() => recycler.IsInitialized && GetPlatformPosition(handler) >= 0 &&
					Equals(carousel.CurrentItem, "A"));

				var reportedCenter = -1;
				carousel.Scrolled += (_, args) => reportedCenter = args.CenterItemIndex;
				carousel.ScrollTo(2, position: ScrollToPosition.Center, animate: false);

				await AssertEventually(() => GetPlatformPosition(handler) is var position && position >= 0 &&
					position % 3 == 2 && reportedCenter == 2 &&
					carousel.Position == 2 && Equals(carousel.CurrentItem, "B"));
			});
		}

		[Theory]
		[InlineData(false, false, false, false)]
		[InlineData(true, true, false, false)]
		[InlineData(false, false, true, false)]
		[InlineData(false, false, false, true)]
		[InlineData(false, false, false, false, 1)]
		[InlineData(false, false, false, false, 2)]
		[InlineData(true, false, false, false, 1)]
		public async Task QueuedScrollSurvivesLoopingRebuildAfterReplay(bool repeatsTarget, bool prependAfterRemoval, bool removeTarget,
			bool scrollToItem, int resetRemovals = 0)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CarouselView, InsertionObservingCarouselHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));
			var third = repeatsTarget ? "D" : "C";
			var items = new LoopingReplayItems { "A", "B", third };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<InsertionObservingCarouselHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				var scrolls = new List<(int Position, int Count)>();

				handler.OnNextInsertion = () =>
				{
					if (removeTarget)
					{
						recycler.SetLayoutManager(new ScrollRecordingLayoutManager(recycler.Context,
							position => scrolls.Add((position, adapter.ItemsSource.Count))));
						Assert.Null(recycler.GetCenteredView());
					}

					if (resetRemovals == 0)
						items.RemoveAt(removeTarget ? 3 : 0);
					else
						for (var i = 0; i < resetRemovals; i++)
							items.RemoveWithReset(0);
					if (prependAfterRemoval)
						items.Insert(0, "X");
				};

				Task.Run(() => items[1] = "R").GetAwaiter().GetResult();
				items.Add("D");
				if (scrollToItem)
				{
					items.Add("E");
					carousel.ScrollTo("D", position: ScrollToPosition.Center, animate: false);
				}
				else
					carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: false);

				if (removeTarget)
				{
					await AssertEventually(() =>
					{
						var cell = recycler.FindChildViewUnder(recycler.Width / 2f, recycler.Height / 2f) as ItemContentView;
						return !adapter.CollectionChangedDispatcher.HasPendingChanges && items.Count == 3 &&
							adapter.ItemsSource.Count == 3 && cell?.View is Label { Text: "A" } &&
							recycler.GetChildAdapterPosition(cell) % items.Count == 0 &&
							carousel.Position == 0 && Equals(carousel.CurrentItem, "A");
					});
					Assert.Same(adapter, recycler.GetAdapter());
					Assert.Contains(scrolls, scroll => scroll.Count == 4 && scroll.Position % 4 == 3);
					Assert.All(scrolls, scroll => Assert.True(scroll.Position >= 0));
					Assert.DoesNotContain(scrolls, scroll => scroll.Count == 3 && scroll.Position % 3 != 0);
					Assert.Equal(new[] { "A", "R", "C" }, items);
					return;
				}

				var ambiguousReset = resetRemovals > 0 && repeatsTarget;
				var expectedItem = ambiguousReset ? "R" : "D";
				var expectedPosition = ambiguousReset ? 0 : resetRemovals == 2 ? 1 : prependAfterRemoval ? 3 : 2;
				await AssertEventually(() =>
				{
					var cell = recycler.FindChildViewUnder(recycler.Width / 2f, recycler.Height / 2f) as ItemContentView;
					return recycler.GetAdapter() != adapter && cell?.View is Label label && label.Text == expectedItem &&
						recycler.GetChildAdapterPosition(cell) % items.Count == expectedPosition &&
						((repeatsTarget && !ambiguousReset) || carousel.Position == expectedPosition) &&
						Equals(carousel.CurrentItem, expectedItem);
				});
				Assert.Equal(resetRemovals == 2 ? new[] { third, "D" } : scrollToItem ? new[] { "R", third, "D", "E" } :
					prependAfterRemoval ? new[] { "X", "R", third, "D" } : new[] { "R", third, "D" }, items);
			});
		}

		[Theory]
		[InlineData(false, "D", 3)]
		[InlineData(true, "D", 3)]
		[InlineData(true, "B", 1)]
		public async Task DirectPlatformScrollDefersQueuedTargetWithoutReenteringScrollHooks(bool useConcretePlatformView, string target, int position)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CarouselView, AdapterTrackingCarouselHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<AdapterTrackingCarouselHandler>(carousel, async handler =>
			{
				var recycler = (AdapterTrackingCarouselRecyclerView)handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var args = new ScrollToRequestEventArgs(target, null, ScrollToPosition.Center, false);
				recycler.TrackedScrollRequest = args;

				Task.Run(() => items[2] = "X").GetAwaiter().GetResult();
				items.Add("D");
				Assert.Equal(3, recycler.GetAdapter().ItemCount);
				if (useConcretePlatformView)
					((MauiCarouselRecyclerView)recycler).ScrollTo(args);
				else
					((IMauiRecyclerView<CarouselView>)recycler).ScrollTo(args);

				await AssertEventually(() => carousel.Position == position && Equals(carousel.CurrentItem, target) &&
					GetPlatformPosition(handler) == position);
				Assert.Equal(1, recycler.TrackedPlatformScrolls);
				Assert.Equal(0, recycler.TrackedRequestHooks);
			});
		}

		[Fact]
		public async Task BackgroundInsertionPolicyRetainsPrecedenceAfterObserverScroll()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CarouselView, InsertionObservingCarouselHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label { WidthRequest = 100 })
			};

			await CreateHandlerAndAddToWindow<InsertionObservingCarouselHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "0"));
				carousel.Position = 40;
				await AssertEventually(() => Equals(carousel.CurrentItem, "40") && GetPlatformPosition(handler) == 40);

				var nativeScrolls = new ScrollRecordingLayoutManager(recycler.Context);
				recycler.SetLayoutManager(nativeScrolls);
				var jumpedInObserver = false;
				handler.OnNextInsertion = () =>
				{
					items[99] = "replacement";
					Assert.False(recycler.IsComputingLayout);
					carousel.ScrollTo(60, position: ScrollToPosition.Center, animate: false);
					jumpedInObserver = nativeScrolls.Targets.Contains(60);
				};
				Task.Run(() =>
				{
					items.Add("first append");
					items.Add("second append");
				}).GetAwaiter().GetResult();

				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				await AssertEventually(() => adapter.ItemCount == 102 && !adapter.CollectionChangedDispatcher.HasPendingChanges);
				Assert.True(jumpedInObserver);
				Assert.Equal("replacement", adapter.ItemsSource.GetItem(99));
				await AssertEventually(() =>
					carousel.Position == 0 && Equals(carousel.CurrentItem, "0") && GetPlatformPosition(handler) == 0,
					message: "The queued replacement restored a position that the insertion policy had superseded.");
			});
		}

		[Theory]
		[InlineData(ScrollToPosition.Start)]
		[InlineData(ScrollToPosition.MakeVisible)]
		public async Task ImmediateJumpReportsPositionBeforeScrolledSubscribers(ScrollToPosition alignment)
		{
			SetupBuilder();
			var carousel = new CarouselView
			{
				Loop = false,
				ItemsSource = new[] { "A", "B", "C" },
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = Assert.IsAssignableFrom<MauiCarouselRecyclerView>(handler.PlatformView);
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => recycler.IsInitialized && GetPlatformPosition(handler) == 0);
				int? positionInScrolled = null;
				carousel.Scrolled += (_, args) =>
				{
					if (args.CenterItemIndex == 1)
						positionInScrolled ??= carousel.Position;
				};

				if (alignment == ScrollToPosition.MakeVisible)
					carousel.ScrollTo(1, animate: false);
				else
					carousel.ScrollTo(1, position: alignment, animate: false);

				await AssertEventually(() => positionInScrolled.HasValue);
				Assert.Equal(1, positionInScrolled);
			});
		}

		[Fact]
		public async Task NonAnimatedCenterJumpAlignsPartiallyVisiblePage()
		{
			SetupBuilder();
			var carousel = new CarouselView
			{
				Loop = false,
				ItemsSource = new[] { "A", "B", "C" },
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => GetPlatformPosition(handler) == 0);
				var layout = Assert.IsAssignableFrom<LinearLayoutManager>(recycler.GetLayoutManager());
				layout.ScrollToPositionWithOffset(1, recycler.Width / 4);
				await AssertEventually(() => layout.FindViewByPosition(1) is { Left: > 0 } page &&
					page.Right > recycler.Width);

				carousel.ScrollTo(1, position: ScrollToPosition.Center, animate: false);

				await AssertEventually(() => GetPlatformPosition(handler) == 1 &&
					carousel.Position == 1 && Equals(carousel.CurrentItem, "B"));
			});
		}

		[Fact]
		public async Task NonloopingReplayKeepsSelectedOccurrenceThroughIndexlessInsertion()
		{
			SetupBuilder();
			var items = new LoopingReplayItems { "A", "X", "D", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				await handler.PlatformView.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));

				Task.Run(() => items[3] = "replacement").GetAwaiter().GetResult();
				items.Add("D");
				carousel.Position = 4;
				items.PrependWithoutIndex("X");

				await AssertEventually(() => carousel.Position == 5 && Equals(carousel.CurrentItem, "D") &&
					GetPlatformPosition(handler) == 5);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task QueuedItemScrollSurvivesLoopingAdapterRebuildOnlyIfTargetRemains(bool removeTarget)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A") && GetPlatformPosition(handler) >= 0);
				var originalAdapter = recycler.GetAdapter();
				var layout = new ScrollRecordingLayoutManager(recycler.Context);
				recycler.SetLayoutManager(layout);

				Task.Run(() => items[0] = "replacement").GetAwaiter().GetResult();
				items.Add("D");
				carousel.ScrollTo("D", position: ScrollToPosition.Center, animate: false);
				// The earlier Add rebuilds from the live source before the queued scroll can run.
				if (removeTarget)
					items.RemoveAt(3);

				Assert.Same(originalAdapter, recycler.GetAdapter());
				var expectedItem = removeTarget ? "replacement" : "D";
				var expectedPosition = items.IndexOf(expectedItem);
				await AssertEventually(() =>
				{
					var centered = (recycler.FindChildViewUnder(recycler.Width / 2f, recycler.Height / 2f)
						as ItemContentView)?.View as Label;
					return recycler.GetAdapter() != originalAdapter && carousel.Position == expectedPosition &&
						Equals(carousel.CurrentItem, expectedItem) && centered?.Text == expectedItem;
				});
				if (removeTarget)
					Assert.DoesNotContain(3, layout.Targets);
				else
					Assert.Contains(3, layout.Targets);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task LoopingRebuildForQueuedPositionCallsUpdateAdapterOverride(bool prepend, bool repeatedTarget)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, AdapterTrackingCarouselHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});
			var items = new ObservableCollection<string> { "A", repeatedTarget ? "D" : "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				ItemsUpdatingScrollMode = prepend ? ItemsUpdatingScrollMode.KeepScrollOffset : ItemsUpdatingScrollMode.KeepItemsInView,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<AdapterTrackingCarouselHandler>(carousel, async handler =>
			{
				var recycler = (AdapterTrackingCarouselRecyclerView)handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var originalAdapter = recycler.GetAdapter();
				ScrollRecordingLayoutManager layout = null;
				if (repeatedTarget)
					recycler.SetLayoutManager(layout = new ScrollRecordingLayoutManager(recycler.Context));

				Task.Run(() => items[0] = "replacement").GetAwaiter().GetResult();
				items.Add("D");
				carousel.Position = 3;
				if (prepend)
					items.Insert(0, "X");

				await AssertEventually(() => recycler.GetAdapter() != originalAdapter && Equals(carousel.CurrentItem, "D") &&
					(repeatedTarget
						? layout.Targets.Exists(target => target % items.Count == 4)
						: carousel.Position == (prepend ? 4 : 3) &&
							(!prepend || GetPlatformPosition(handler) % items.Count == 4)));
				Assert.Same(recycler.GetAdapter(), recycler.AdapterSeenByOverride);
				recycler.Observer.Events.Clear();
				items.Add("E");
				await AssertEventually(() => recycler.Observer.Events.Contains($"insert:{(prepend ? 5 : 4)}:1"));
			});
		}

		[Theory]
		[InlineData("MoveDuringCorrectedPosition", 4, "D")]
		[InlineData("RemoveDuringCorrectedPosition", 3, "D")]
		[InlineData("IntroduceEarlierDuplicate", 3, "D")]
		[InlineData("PrependAfterIndexedScroll", 4, "D")]
		[InlineData("PrependWithoutIndex", 4, "D")]
		[InlineData("PrependWithoutIndexWithDuplicate", 4, "D")]
		[InlineData("PrependRepeatedItemWithoutIndex", 5, "D")]
		[InlineData("PrependRepeatedItemAfterQueuedReplacement", 5, "D")]
		[InlineData("RemoveWithoutIndex", 1, "D")]
		[InlineData("RemoveOtherDuplicateWithoutIndex", 1, "D")]
		[InlineData("MoveWithoutOldIndex", 1, "D")]
		[InlineData("MoveWithoutOldIndexWithRepeatedTarget", 2, "D")]
		[InlineData("AmbiguousMoveWithoutOldIndex", 0, "B")]
		[InlineData("ReplaceWithoutIndexKeepingTarget", 3, "D")]
		[InlineData("ReplaceWithoutIndexKeepingDuplicateTarget", 3, "D")]
		[InlineData("GrowReplacementWithoutIndexKeepingDuplicateTarget", 4, "D")]
		[InlineData("EmptyReplacementWithoutIndexKeepingDuplicateTarget", 2, "D")]
		[InlineData("InsertAsReplacementWithoutIndexKeepingDuplicateTarget", 4, "D")]
		[InlineData("ReorderWithinReplacement", 2, "D")]
		[InlineData("RemoveEarlierItemWithReset", 2, "D")]
		[InlineData("RemoveSelectedDuplicate", 0, "replacement")]
		public async Task LoopingRebuildRetainsTheRequestedOccurrence(string mutation, int expectedPosition, string expectedItem)
		{
			SetupBuilder();
			var moveDuringCorrection = mutation == "MoveDuringCorrectedPosition";
			var removeDuringCorrection = mutation == "RemoveDuringCorrectedPosition";
			var removeTarget = mutation == "RemoveSelectedDuplicate";
			var removeOtherDuplicate = mutation == "RemoveOtherDuplicateWithoutIndex";
			var ambiguousMove = mutation == "AmbiguousMoveWithoutOldIndex";
			var repeatedMove = mutation == "MoveWithoutOldIndexWithRepeatedTarget";
			var queuedReplacement = mutation == "PrependRepeatedItemAfterQueuedReplacement";
			var repeatedPrepend = queuedReplacement || mutation == "PrependRepeatedItemWithoutIndex";
			var replaceKeepingDuplicate = mutation == "ReplaceWithoutIndexKeepingDuplicateTarget";
			var growReplacement = mutation == "GrowReplacementWithoutIndexKeepingDuplicateTarget";
			var emptyReplacement = mutation == "EmptyReplacementWithoutIndexKeepingDuplicateTarget";
			var insertAsReplacement = mutation == "InsertAsReplacementWithoutIndexKeepingDuplicateTarget";
			var repeatedTarget = repeatedPrepend || repeatedMove || removeOtherDuplicate || replaceKeepingDuplicate || growReplacement || emptyReplacement || insertAsReplacement ||
				mutation is "IntroduceEarlierDuplicate" or "PrependWithoutIndexWithDuplicate";
			var items = ambiguousMove
				? new LoopingReplayItems { "A", "B", "C", "D" }
				: repeatedMove
				? new LoopingReplayItems { "A", "B", "D", "C" }
				: repeatedPrepend
				? new LoopingReplayItems { "A", queuedReplacement ? "B" : "X", "D", "C" }
				: new LoopingReplayItems { "A", removeTarget || removeOtherDuplicate || replaceKeepingDuplicate || growReplacement || emptyReplacement || insertAsReplacement ||
					mutation == "PrependWithoutIndexWithDuplicate" ? "D" : "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				ItemsUpdatingScrollMode = removeTarget || replaceKeepingDuplicate || mutation == "ReplaceWithoutIndexKeepingTarget"
					? ItemsUpdatingScrollMode.KeepItemsInView
					: ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A") && GetPlatformPosition(handler) >= 0);
				var originalAdapter = recycler.GetAdapter();
				RecyclerView.Adapter adapterDuringCorrection = null;
				if (moveDuringCorrection || removeDuringCorrection)
					carousel.PositionChanged += (_, args) =>
					{
						if (args.CurrentPosition == 4 && adapterDuringCorrection is null)
						{
							adapterDuringCorrection = recycler.GetAdapter();
							if (removeDuringCorrection)
								items.RemoveAt(0);
							else
								items.Move(0, 1);
						}
					};

				if (mutation is "RemoveWithoutIndex" or "MoveWithoutOldIndex" || removeOtherDuplicate || repeatedMove || ambiguousMove)
				{
					Task.Run(() => items.RemoveAt(0)).GetAwaiter().GetResult();
					items.Add("D");
					carousel.Position = items.Count - 1;
					if (mutation == "MoveWithoutOldIndex")
						items.MoveWithoutOldIndex(0, 2);
					else if (repeatedMove)
						items.MoveWithoutOldIndex(0, 3);
					else if (ambiguousMove)
						items.MoveWithoutOldIndex(2, 3);
					else
						items.RemoveWithoutIndex(0);
				}
				else
				{
					Task.Run(() => items[0] = "replacement").GetAwaiter().GetResult();
					items.Add("D");
					if (queuedReplacement)
						items[1] = "X";
					if (mutation == "PrependAfterIndexedScroll")
					{
						carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: false);
						items.Insert(0, "X");
					}
					else
					{
						carousel.Position = items.Count - 1;
						if (removeTarget)
							items.RemoveAt(3);
						else if (mutation == "RemoveEarlierItemWithReset")
							items.RemoveWithReset(2);
						else if (moveDuringCorrection || removeDuringCorrection)
							items.Insert(0, "X");
						else if (repeatedPrepend || mutation is "PrependWithoutIndex" or "PrependWithoutIndexWithDuplicate")
							items.PrependWithoutIndex("X");
						else if (growReplacement)
							items.GrowReplacementWithoutIndex(2, "X", "Y");
						else if (emptyReplacement)
							items.ReplaceWithEmptyRangeWithoutIndex(2);
						else if (insertAsReplacement)
							items.InsertAsReplacementWithoutIndex(2, "X");
						else if (replaceKeepingDuplicate || mutation == "ReplaceWithoutIndexKeepingTarget")
							items.ReplaceFirstOfPairWithoutIndex(2, "X");
						else if (mutation == "ReorderWithinReplacement")
							items.SwapAdjacentWithReplace(2);
						else
							items[1] = "D";
					}
				}

				Assert.Same(originalAdapter, recycler.GetAdapter());
				await AssertEventually(() =>
				{
					var cell = recycler.FindChildViewUnder(recycler.Width / 2f, recycler.Height / 2f) as ItemContentView;
					// Managed loop reporting looks up BindingContext, which cannot distinguish equal occurrences.
					return recycler.GetAdapter() != originalAdapter && cell?.View is Label label &&
						recycler.GetChildAdapterPosition(cell) % items.Count == expectedPosition &&
						(repeatedTarget || carousel.Position == expectedPosition) &&
						Equals(carousel.CurrentItem, expectedItem) && label.Text == expectedItem;
				});
				if (moveDuringCorrection)
				{
					Assert.NotNull(adapterDuringCorrection);
					Assert.Same(adapterDuringCorrection, recycler.GetAdapter());
					Assert.Equal(new[] { "replacement", "X", "B", "C", "D" }, items);
				}
				if (removeDuringCorrection)
				{
					Assert.NotNull(adapterDuringCorrection);
					Assert.Same(adapterDuringCorrection, recycler.GetAdapter());
					Assert.Equal(new[] { "replacement", "B", "C", "D" }, items);
				}
			});
		}

		sealed class LoopingReplayItems : ObservableCollection<string>
		{
			public void AppendWithoutIndex(string item)
			{
				Items.Add(item);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item));
			}

			public void PrependWithReset(string item)
			{
				CheckReentrancy();
				Items.Insert(0, item);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
			}

			public void RemoveWithReset(int index)
			{
				CheckReentrancy();
				Items.RemoveAt(index);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
			}

			public void MoveWithoutOldIndex(int oldIndex, int newIndex)
			{
				var item = Items[oldIndex];
				Items.RemoveAt(oldIndex);
				Items.Insert(newIndex, item);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, item, newIndex, -1));
			}

			public void RemoveWithoutIndex(int index)
			{
				var item = Items[index];
				Items.RemoveAt(index);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, item));
			}

			public void PrependWithoutIndex(string item)
			{
				Items.Insert(0, item);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item));
			}

			public void SwapAdjacentWithReplace(int index)
			{
				var oldItems = new[] { Items[index], Items[index + 1] };
				var newItems = new[] { oldItems[1], oldItems[0] };
				Items[index] = newItems[0];
				Items[index + 1] = newItems[1];
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, newItems, oldItems, index));
			}

			public void ReplaceFirstOfPairWithoutIndex(int index, string item)
			{
				var oldItems = new[] { Items[index], Items[index + 1] };
				var newItems = new[] { item, oldItems[1] };
				Items[index] = item;
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, newItems, oldItems));
			}

			public void GrowReplacementWithoutIndex(int index, string first, string second)
			{
				var oldItems = new[] { Items[index] };
				Items[index] = first;
				Items.Insert(index + 1, second);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, new[] { first, second }, oldItems));
			}

			public void ReplaceWithEmptyRangeWithoutIndex(int index)
			{
				var oldItems = new[] { Items[index] };
				Items.RemoveAt(index);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, Array.Empty<string>(), oldItems));
			}

			public void InsertAsReplacementWithoutIndex(int index, string item)
			{
				Items.Insert(index, item);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, new[] { item }, Array.Empty<string>()));
			}
		}

		[Theory]
		[InlineData(false, false, false, false, false, false)]
		[InlineData(true, false, false, false, false, false)]
		[InlineData(false, true, false, false, false, false)]
		[InlineData(false, false, true, false, false, false)]
		[InlineData(false, false, true, true, false, false)]
		[InlineData(false, false, true, false, true, false)]
		[InlineData(false, false, true, false, true, true)]
		[InlineData(false, false, true, false, true, true, true)]
		public async Task QueuedScrollPreservesCarouselViewOverrideOffset(bool useRequestHook, bool directPlatform,
			bool concrete, bool synchronousAppend, bool replayOverride, bool prepend, bool translateTarget = false)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CarouselView, AdapterTrackingCarouselHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));
			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => i.ToString()));
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Position = 40,
				Loop = false,
				ItemsUpdatingScrollMode = concrete && !replayOverride ? ItemsUpdatingScrollMode.KeepItemsInView : ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label { WidthRequest = 80 })
			};

			await CreateHandlerAndAddToWindow<AdapterTrackingCarouselHandler>(carousel, async handler =>
			{
				var recycler = (AdapterTrackingCarouselRecyclerView)handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "40") && GetPlatformPosition(handler) == 40);
				var manager = new ScrollOffsetRecordingLayoutManager(recycler.Context, 60);
				recycler.SetLayoutManager(manager);
				recycler.CustomScrollIndex = 60;
				recycler.OffsetInRequestHook = useRequestHook;
				recycler.OffsetAfterNativeScroll = concrete && !synchronousAppend && !replayOverride;

				// The tail removal must touch the pending replacement or it can run before it.
				Task.Run(() => items[prepend ? 0 : 99] = "replacement").GetAwaiter().GetResult();
				const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
				AppContext.TryGetSwitch(switchName, out var originalValue);
				try
				{
					AppContext.SetSwitch(switchName, synchronousAppend);
					if (prepend)
						items.Insert(0, "prefix");
					else if (replayOverride)
						items.RemoveAt(99);
					else
						items.Add("tail");
				}
				finally
				{
					AppContext.SetSwitch(switchName, originalValue);
				}
				if (concrete)
				{
					Assert.Equal(synchronousAppend ? 101 : 100, recycler.GetAdapter().ItemCount);
					var args = new ScrollToRequestEventArgs(60, -1, ScrollToPosition.Start, false);
					recycler.TrackedScrollRequest = args;
					var scrollSwitch = MauiCarouselRecyclerView.ReplayConcretePlatformScrollSwitch;
					AppContext.TryGetSwitch(scrollSwitch, out var originalScrollValue);
					try
					{
						AppContext.SetSwitch(scrollSwitch, replayOverride);
						recycler.ScrollTo(args);
					}
					finally
					{
						AppContext.SetSwitch(scrollSwitch, originalScrollValue);
					}
				}
				else if (directPlatform)
					((IMauiRecyclerView<CarouselView>)recycler).ScrollTo(new ScrollToRequestEventArgs(60, -1, ScrollToPosition.Start, false));
				else
					carousel.ScrollTo(60, position: ScrollToPosition.Start, animate: false);
				Assert.Equal(synchronousAppend || replayOverride ? 1 : 0, recycler.CustomScrolls);

				global::Android.Views.View translatedTarget = null;
				if (translateTarget)
				{
					recycler.ScrollApplied = _ => recycler.AfterLayout = () =>
					{
						translatedTarget = manager.FindViewByPosition(60);
						if (translatedTarget is not null)
							translatedTarget.TranslationX = recycler.Width;
					};
				}

				try
				{
					await AssertEventually(() => recycler.GetAdapter() is ItemsViewAdapter<CarouselView, IItemsViewSource> adapter &&
						adapter.ItemCount == (replayOverride && !prepend ? 99 : 101) && recycler.CustomScrolls == (replayOverride ? 2 : 1) &&
						!adapter.CollectionChangedDispatcher.HasPendingChanges);
					Assert.Equal(24, manager.LastOffset);
					if (concrete)
						Assert.Equal(replayOverride ? 2 : 1, recycler.TrackedPlatformScrolls);
					if (translateTarget)
						await AssertEventually(() => translatedTarget is { TranslationX: > 0 } &&
							carousel.Position == 60 && Equals(carousel.CurrentItem, "59"),
							message: "Transient native translation prevented reporting the laid-out selection.");
				}
				finally
				{
					if (translateTarget)
					{
						recycler.ScrollApplied = null;
						recycler.AfterLayout = null;
						if (translatedTarget is not null)
							translatedTarget.TranslationX = 0;
					}
				}

				if (replayOverride)
				{
					await AssertEventually(() =>
					{
						var centered = recycler.FindChildViewUnder(recycler.Width / 2f, recycler.Height / 2f);
						return centered != null && recycler.GetChildAdapterPosition(centered) == 60;
					}, message: "The native carousel did not settle on the override's requested item and offset.");
					await AssertEventually(() => carousel.Position == 60 && Equals(carousel.CurrentItem, prepend ? "59" : "60"),
						message: "CarouselView selection did not match the centered native item after the custom offset.");
				}
			});
		}

		[Fact]
		public async Task OnScrollToAppliedOnlyReportsExplicitCarouselViewScrolls()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CarouselView, AdapterTrackingCarouselHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<AdapterTrackingCarouselHandler>(carousel, async handler =>
			{
				var recycler = (AdapterTrackingCarouselRecyclerView)handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A") && GetPlatformPosition(handler) == 0);
				recycler.AppliedScrolls.Clear();

				Task.Run(() => items[1] = "R").GetAwaiter().GetResult();
				const string switchName = ItemsViewCollectionChangedDispatcher.SynchronousAppendSwitch;
				AppContext.TryGetSwitch(switchName, out var originalValue);
				try
				{
					AppContext.SetSwitch(switchName, false);
					items.Add("D");
				}
				finally
				{
					AppContext.SetSwitch(switchName, originalValue);
				}
				var adapter = Assert.IsAssignableFrom<ItemsViewAdapter<CarouselView, IItemsViewSource>>(recycler.GetAdapter());
				Assert.True(adapter.CollectionChangedDispatcher.HasPendingMainThreadChanges);
				Assert.Equal(-1, adapter.GetPositionForItem("D"));
				carousel.CurrentItem = "D";
				Assert.Equal(0, carousel.Position);
				await AssertEventually(() => !adapter.CollectionChangedDispatcher.HasPendingChanges &&
					carousel.Position == 3 && Equals(carousel.CurrentItem, "D") && GetPlatformPosition(handler) == 3);
				Assert.Empty(recycler.AppliedScrolls);

				carousel.ScrollTo(1, position: ScrollToPosition.Center, animate: false);
				await AssertEventually(() => GetPlatformPosition(handler) == 1);
				Assert.Equal((1, 1), Assert.Single(recycler.AppliedScrolls));
			});
		}

		[Fact]
		public async Task RebuiltLoopingCarouselKeepsExplicitScrollTargetWhenScrollHookRemovesEarlierItem()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CarouselView, AdapterTrackingCarouselHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<AdapterTrackingCarouselHandler>(carousel, async handler =>
			{
				var recycler = (AdapterTrackingCarouselRecyclerView)handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A") && GetPlatformPosition(handler) >= 0);
				var originalAdapter = recycler.GetAdapter();
				var removed = false;
				recycler.ScrollApplied = args =>
				{
					Assert.Equal("D", args.Item);
					Assert.NotSame(originalAdapter, recycler.GetAdapter());
					removed = items.Remove("B");
				};

				Task.Run(() => items.RemoveAt(0)).GetAwaiter().GetResult();
				items.Add("D");
				carousel.ScrollTo("D", position: ScrollToPosition.Center, animate: false);
				Assert.Same(originalAdapter, recycler.GetAdapter());
				Assert.False(removed);

				await AssertEventually(() =>
				{
					var cell = recycler.FindChildViewUnder(recycler.Width / 2f, recycler.Height / 2f) as ItemContentView;
					return removed && carousel.Position == 1 && Equals(carousel.CurrentItem, "D") &&
						GetPlatformPosition(handler) % items.Count == 1 && (cell?.View as Label)?.Text == "D";
				});
				Assert.Equal(new[] { "C", "D" }, items);
			});
		}

		sealed class ScrollOffsetRecordingLayoutManager(global::Android.Content.Context context, int target)
			: LinearLayoutManager(context, LinearLayoutManager.Horizontal, false)
		{
			public int LastOffset { get; private set; } = -1;

			public override void ScrollToPositionWithOffset(int position, int offset)
			{
				if (position == target)
					LastOffset = offset;
				base.ScrollToPositionWithOffset(position, offset);
			}
		}

		class AdapterTrackingCarouselHandler : CarouselViewHandler
		{
			protected override RecyclerView CreatePlatformView() =>
				new AdapterTrackingCarouselRecyclerView(Context, GetItemsLayout, CreateAdapter);
		}

		sealed class TextCellTrackingCarouselHandler : AdapterTrackingCarouselHandler
		{
			protected override ItemsViewAdapter<CarouselView, IItemsViewSource> CreateAdapter() =>
				new FullPageTextCarouselAdapter(VirtualView);
		}

		sealed class FullPageTextCarouselAdapter(CarouselView carousel) : CarouselViewAdapter<CarouselView, IItemsViewSource>(carousel)
		{
			public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
			{
				var holder = base.OnCreateViewHolder(parent, viewType);
				holder.ItemView.LayoutParameters = new RecyclerView.LayoutParams(
					RecyclerView.LayoutParams.MatchParent, RecyclerView.LayoutParams.MatchParent);
				return holder;
			}
		}

		sealed class AdapterTrackingCarouselRecyclerView(
			global::Android.Content.Context context, Func<IItemsLayout> getItemsLayout,
			Func<ItemsViewAdapter<CarouselView, IItemsViewSource>> getAdapter)
			: MauiCarouselRecyclerView(context, getItemsLayout, getAdapter)
		{
			public RecyclerView.Adapter AdapterSeenByOverride { get; private set; }
			public ReplacementObserver Observer { get; } = new();
			public int CustomScrollIndex { get; set; } = -1;
			public int CustomScrolls { get; private set; }
			public bool OffsetInRequestHook { get; set; }
			public bool OffsetAfterNativeScroll { get; set; }
			public ScrollToRequestEventArgs TrackedScrollRequest { get; set; }
			public int TrackedPlatformScrolls { get; private set; }
			public int TrackedRequestHooks { get; private set; }
			public List<(int Index, int Position)> AppliedScrolls { get; } = new();
			public Action<ScrollToRequestEventArgs> ScrollApplied { get; set; }
			public Action AfterLayout { get; set; }

			protected override void OnLayout(bool changed, int l, int t, int r, int b)
			{
				base.OnLayout(changed, l, t, r, b);
				var callback = AfterLayout;
				if (callback is null || this.GetCenteredView() is not (ItemContentView { View: Label } or TextView))
					return;

				AfterLayout = null;
				callback();
			}

			public override void ScrollTo(ScrollToRequestEventArgs args)
			{
				if (ReferenceEquals(args, TrackedScrollRequest))
					TrackedPlatformScrolls++;
				base.ScrollTo(args);
				if (!OffsetInRequestHook && !OffsetAfterNativeScroll)
					ApplyOffset(args);
			}

			protected override void OnScrollToApplied(ScrollToRequestEventArgs args, int position)
			{
				AppliedScrolls.Add((args.Index, position));
				var callback = ScrollApplied;
				ScrollApplied = null;
				callback?.Invoke(args);
				if (OffsetAfterNativeScroll)
					ApplyOffset(args, position);
			}

			protected override void ScrollToRequested(object sender, ScrollToRequestEventArgs args)
			{
				if (ReferenceEquals(args, TrackedScrollRequest))
					TrackedRequestHooks++;
				base.ScrollToRequested(sender, args);
				if (OffsetInRequestHook)
					ApplyOffset(args);
			}

			void ApplyOffset(ScrollToRequestEventArgs args, int? position = null)
			{
				if (args.Mode == ScrollToMode.Position && args.Index == CustomScrollIndex &&
					GetLayoutManager() is LinearLayoutManager manager)
				{
					CustomScrolls++;
					manager.ScrollToPositionWithOffset(position ?? DetermineTargetPosition(args), 24);
				}
			}

			public override void UpdateAdapter()
			{
				StopObservingAdapter();
				base.UpdateAdapter();
				AdapterSeenByOverride = GetAdapter();
				AdapterSeenByOverride?.RegisterAdapterDataObserver(Observer);
			}

			protected override void Dispose(bool disposing)
			{
				if (disposing)
				{
					StopObservingAdapter();
					Observer.Dispose();
				}
				base.Dispose(disposing);
			}

			void StopObservingAdapter()
			{
				if (AdapterSeenByOverride is { } adapter && !adapter.IsDisposed())
					adapter.UnregisterAdapterDataObserver(Observer);
				AdapterSeenByOverride = null;
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NewerScrollToSupersedesQueuedPosition(bool byItem)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await recyclerView.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var layout = new ScrollRecordingLayoutManager(recyclerView.Context);
				recyclerView.SetLayoutManager(layout);

				Task.Run(() => items[2] = "replacement").GetAwaiter().GetResult();
				items.Add("D");
				carousel.Position = 3;
				if (byItem)
					carousel.ScrollTo("B", position: ScrollToPosition.Center, animate: false);
				else
					carousel.ScrollTo(1, position: ScrollToPosition.Center, animate: false);

				await AssertEventually(() => recyclerView.GetAdapter().ItemCount == 4 &&
					carousel.Position == 1 && Equals(carousel.CurrentItem, "B") && GetPlatformPosition(handler) == 1);
				Assert.Contains(1, layout.Targets);
				Assert.DoesNotContain(3, layout.Targets);
			});
		}

		[Theory]
		[InlineData("position-after-current-item", false)]
		[InlineData("current-item", false)]
		[InlineData("newer-current-item", false)]
		[InlineData("scroll-to-item", false)]
		[InlineData("scroll-to-appended-index", false)]
		[InlineData("removed-item-after-scroll", false)]
		[InlineData("position-with-missing-scroll", false)]
		[InlineData("position-with-missing-scroll", true)]
		public async Task ExplicitSelectionUsesPendingCollection(string request, bool loop)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = loop,
				ItemsUpdatingScrollMode = request is "current-item" or "newer-current-item" or "position-after-current-item"
					? ItemsUpdatingScrollMode.KeepItemsInView : ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				ScrollRecordingLayoutManager layout = null;
				if (request == "position-after-current-item")
					recycler.SetLayoutManager(layout = new ScrollRecordingLayoutManager(recycler.Context));

				Task.Run(() => items[2] = "replacement").GetAwaiter().GetResult();
				items.Add("D");
				if (!loop)
					Assert.Equal(3, recycler.GetAdapter().ItemCount);

				string expected = "D";
				switch (request)
				{
					case "current-item":
						carousel.CurrentItem = "D";
						break;
					case "newer-current-item":
						carousel.CurrentItem = "D";
						items.Add("E");
						carousel.CurrentItem = expected = "E";
						break;
					case "scroll-to-item":
						carousel.ScrollTo("D", position: ScrollToPosition.Center, animate: false);
						break;
					case "scroll-to-appended-index":
						carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: false);
						break;
					case "removed-item-after-scroll":
						carousel.ScrollTo("D", position: ScrollToPosition.Center, animate: false);
						carousel.ScrollTo("C", position: ScrollToPosition.Center, animate: false);
						break;
					case "position-with-missing-scroll":
						carousel.Position = 3;
						carousel.ScrollTo("missing", animate: false);
						break;
					case "position-after-current-item":
						carousel.CurrentItem = "D";
						carousel.Position = 1;
						expected = "B";
						break;
				}

				var position = items.IndexOf(expected);
				await AssertEventually(() => carousel.Position == position && Equals(carousel.CurrentItem, expected) &&
					GetPlatformPosition(handler) % items.Count == position);
				if (layout != null)
				{
					Assert.Contains(1, layout.Targets);
					Assert.DoesNotContain(3, layout.Targets);
				}
			});
		}

		[Fact]
		public async Task PositionRejectsRemovedIndexFromStaleAdapterSnapshot()
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "A", "B", "C" };
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => Equals(carousel.CurrentItem, "A"));
				var layout = new ScrollRecordingLayoutManager(recycler.Context);
				recycler.SetLayoutManager(layout);

				Task.Run(() => items[2] = "replacement").GetAwaiter().GetResult();
				items.RemoveAt(2);
				Assert.Equal(3, recycler.GetAdapter().ItemCount);
				Assert.Throws<IndexOutOfRangeException>(() => { carousel.Position = 2; });
				carousel.Position = 0;

				await AssertEventually(() => recycler.GetAdapter().ItemCount == 2);
				Assert.DoesNotContain(2, layout.Targets);
			});
		}

		[Fact]
		public async Task PositionMappingWithoutPendingChangesDoesNotAllocateReplayCallbacks()
		{
			SetupBuilder();
			var carousel = new CarouselView { Loop = false };
			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recycler = handler.PlatformView;
				await recycler.WaitForLayoutOrNonZeroSize();
				var platformCarousel = Assert.IsAssignableFrom<IMauiCarouselRecyclerView>(recycler);
				Assert.Equal(0, recycler.GetAdapter().ItemCount);

				for (int i = 0; i < 64; i++)
					platformCarousel.UpdateFromPosition();
				var start = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < 256; i++)
					platformCarousel.UpdateFromPosition();
				var allocated = GC.GetAllocatedBytesForCurrentThread() - start;

				Assert.InRange(allocated, 0, 128);
			});
		}

		sealed class ScrollRecordingLayoutManager(global::Android.Content.Context context, Action<int> onScroll = null)
			: LinearLayoutManager(context, LinearLayoutManager.Horizontal, false)
		{
			public List<int> Targets { get; } = new();

			public override void ScrollToPosition(int position)
			{
				Targets.Add(position);
				onScroll?.Invoke(position);
				base.ScrollToPosition(position);
			}
		}

		async Task VerifyIndexlessCollectionChange(int beforePosition, string beforeItem, int afterPosition, string afterItem,
			Action<IndexlessCarouselItems> change, string[] initialItems = null, string expectedNotification = null)
		{
			SetupBuilder();

			var items = new IndexlessCarouselItems(initialItems ?? new[] { "A", "B", "C", "D" });
			var carousel = new CarouselView
			{
				ItemsSource = items,
				Loop = false,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				Position = beforePosition,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await recyclerView.WaitForLayoutOrNonZeroSize();

				bool ShowsItem(int position, string item)
				{
					var cell = recyclerView.FindChildViewUnder(recyclerView.Width / 2f, recyclerView.Height / 2f) as ItemContentView;
					return carousel.Position == position && Equals(carousel.CurrentItem, item)
						&& GetPlatformPosition(handler) == position && (cell?.View as Label)?.Text == item;
				}

				await AssertEventually(() => ShowsItem(beforePosition, beforeItem), message: $"Expected {beforeItem} at position {beforePosition} before the change.");
				if (expectedNotification == null)
					change(items);
				else
				{
					var adapter = recyclerView.GetAdapter();
					using var observer = new ReplacementObserver();
					adapter.RegisterAdapterDataObserver(observer);
					try
					{
						change(items);
						Assert.Equal(expectedNotification, Assert.Single(observer.Events));
					}
					finally
					{
						adapter.UnregisterAdapterDataObserver(observer);
					}
				}
				await AssertEventually(() => ShowsItem(afterPosition, afterItem), message: $"Expected {afterItem} at position {afterPosition} after the change.");
			});
		}

		sealed class IndexlessCarouselItems(string[] items) : IEnumerable<string>, INotifyCollectionChanged
		{
			readonly List<string> _items = new(items);

			public event NotifyCollectionChangedEventHandler CollectionChanged;

			public void Clear()
			{
				_items.Clear();
				CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
			}

			public void AppendWithoutIndex(string item)
			{
				_items.Add(item);
				CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item));
			}

			public void AppendWithIndex(string item)
			{
				var index = _items.Count;
				_items.Add(item);
				CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item, index));
			}

			public void RemoveWithoutIndex(int index)
			{
				var item = _items[index];
				_items.RemoveAt(index);
				CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, item));
			}

			public void Replace(int index, string item)
			{
				var oldItem = _items[index];
				_items[index] = item;
				CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, item, oldItem));
			}

			public void ReplaceRange(int index, int oldCount, params string[] items)
			{
				var oldItems = _items.GetRange(index, oldCount);
				_items.RemoveRange(index, oldCount);
				_items.InsertRange(index, items);
				CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, items, oldItems));
			}

			public void InsertFirst(string item)
			{
				_items.Insert(0, item);
				CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item));
			}

			public IEnumerator<string> GetEnumerator() => _items.GetEnumerator();

			IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
		}

		class CarouselItem
		{
			public CarouselItem(int index) => Index = index;

			public int Index { get; }
		}

		[Fact(DisplayName = "Vertical Drag On Horizontal CarouselView Is Not Intercepted")]
		public async Task VerticalDragOnHorizontalCarouselIsNotIntercepted()
		{
			SetupBuilder();

			var data = new ObservableCollection<string> { "Item 1", "Item 2", "Item 3" };

			var template = new DataTemplate(() => new Grid { new Label() });

			var carouselView = new CarouselView
			{
				ItemTemplate = template,
				ItemsSource = data,
				IsSwipeEnabled = true,
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async (handler) =>
			{
				var recyclerView = handler.PlatformView;
				await recyclerView.WaitForLayoutOrNonZeroSize();

				// A vertical-dominant drag with a horizontal component large enough that the base
				// RecyclerView would otherwise treat it as a horizontal page swipe. The fix must
				// detect the off-axis gesture and delegate it to nested scrollable content, so
				// OnInterceptTouchEvent returns false. Without the fix, the carousel intercepts it.
				bool intercepted = SimulateDragIntercept(recyclerView, deltaX: 80, deltaY: 400);

				Assert.False(intercepted);
			});
		}

		// Dispatches a synthetic down/move/up gesture to the RecyclerView's touch-interception
		// pipeline and reports whether the move was intercepted by the carousel.
		static bool SimulateDragIntercept(RecyclerView recyclerView, float deltaX, float deltaY)
		{
			const float startX = 200f;
			const float startY = 200f;
			long downTime = global::Android.OS.SystemClock.UptimeMillis();

			var down = MotionEvent.Obtain(downTime, downTime, MotionEventActions.Down, startX, startY, 0);
			recyclerView.OnInterceptTouchEvent(down);
			down.Recycle();

			var move = MotionEvent.Obtain(downTime, downTime + 16, MotionEventActions.Move, startX + deltaX, startY + deltaY, 0);
			bool intercepted = recyclerView.OnInterceptTouchEvent(move);
			move.Recycle();

			var up = MotionEvent.Obtain(downTime, downTime + 32, MotionEventActions.Up, startX + deltaX, startY + deltaY, 0);
			recyclerView.OnInterceptTouchEvent(up);
			up.Recycle();

			return intercepted;
		}

		RecyclerView GetPlatformCarouselView(CarouselViewHandler carouselViewHandler) =>
			carouselViewHandler.PlatformView;

		int GetPlatformPosition(CarouselViewHandler carouselViewHandler)
		{
			var recyclerView = GetPlatformCarouselView(carouselViewHandler);

			var linearLayoutManager = recyclerView.GetLayoutManager() as LinearLayoutManager;

			if (linearLayoutManager is not null)
			{
				return linearLayoutManager.FindFirstCompletelyVisibleItemPosition();
			}

			return -1;
		}

		bool CheckPosition(int positionA, int positionB)
		{

			string s1 = positionA.ToString();
			string s2 = positionB.ToString();

			int n1 = s1.Length;
			int n2 = s2.Length;

			if (n1 < n2)
			{
				return false;
			}

			for (int i = 0; i < n2; i++)
			{
				if (s1[n1 - i - 1] != s2[n2 - i - 1])
				{
					return false;
				}
			}

			return true;
		}

		[Fact(DisplayName = "IndicatorView Provides Correct TalkBack Accessibility Description")]
		public async Task IndicatorViewProvidesCorrectTalkBackAccessibilityDescription()
		{
			SetupBuilder();

			var carouselView = new CarouselView
			{
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" }
			};

			var indicatorView = new IndicatorView();
			carouselView.IndicatorView = indicatorView;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async (handler) =>
			{
				await handler.PlatformView.WaitForLayoutOrNonZeroSize();

				var indicatorHandler = CreateHandler<IndicatorViewHandler>(indicatorView);
				var mauiPageControl = indicatorHandler.PlatformView as MauiPageControl;

				Assert.NotNull(mauiPageControl);
				Assert.Equal(3, mauiPageControl.ChildCount);

				// Verify the selected indicator (position 0)
				var firstIndicator = mauiPageControl.GetChildAt(0) as ImageView;
				Assert.NotNull(firstIndicator);
				Assert.Equal("Item 1 of 3, selected", firstIndicator.ContentDescription);

				// Verify non-selected indicators
				var secondIndicator = mauiPageControl.GetChildAt(1) as ImageView;
				Assert.NotNull(secondIndicator);
				Assert.Equal("Item 2 of 3", secondIndicator.ContentDescription);

				var thirdIndicator = mauiPageControl.GetChildAt(2) as ImageView;
				Assert.NotNull(thirdIndicator);
				Assert.Equal("Item 3 of 3", thirdIndicator.ContentDescription);

				// Change the selected position and verify descriptions update correctly
				await InvokeOnMainThreadAsync(() => carouselView.Position = 1);
				await handler.PlatformView.WaitForLayoutOrNonZeroSize();

				Assert.Equal("Item 1 of 3", (mauiPageControl.GetChildAt(0) as ImageView)?.ContentDescription);
				Assert.Equal("Item 2 of 3, selected", (mauiPageControl.GetChildAt(1) as ImageView)?.ContentDescription);
				Assert.Equal("Item 3 of 3", (mauiPageControl.GetChildAt(2) as ImageView)?.ContentDescription);
			});
		}
	}
}