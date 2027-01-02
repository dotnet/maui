using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Handlers.Items2;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using Xunit.Sdk;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CollectionViewTests
	{
		[Theory]
		[InlineData(FlowDirection.LeftToRight, false)]
		[InlineData(FlowDirection.LeftToRight, true)]
		[InlineData(FlowDirection.RightToLeft, false)]
		[InlineData(FlowDirection.RightToLeft, true)]
		public async Task ScrollToGroupAlignsOffscreenHorizontalHeaderAtLeadingEdge(FlowDirection direction, bool animate)
		{
			SetupBuilder();

			const int targetIndex = 7;
			var groups = Enumerable.Range(0, 16)
				.Select(_ => new[] { 56d, 96d, 144d, 56d, 96d }).ToArray();
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 120,
				FlowDirection = direction,
				IsGrouped = true,
				ItemsSource = groups,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal),
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				ItemTemplate = new DataTemplate(() =>
				{
					var item = new Label { Text = "Item" };
					item.SetBinding(VisualElement.WidthRequestProperty, ".");
					return item;
				}),
				GroupHeaderTemplate = new DataTemplate(() => new Label { WidthRequest = 48, Text = "Group" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = handler.Controller.CollectionView;
				bool rtl = direction == FlowDirection.RightToLeft;
				await AssertEventually(() => native.Window is not null && native.Bounds.Width > 0 &&
					native.NumberOfSections() == groups.Length && native.ContentSize.Width > 2 * native.Bounds.Width);
				Assert.Equal(rtl ? UIUserInterfaceLayoutDirection.RightToLeft : UIUserInterfaceLayoutDirection.LeftToRight,
					native.EffectiveUserInterfaceLayoutDirection);

				using var headerPath = NSIndexPath.FromItemSection(0, targetIndex);
				Assert.Null(native.GetSupplementaryView(UICollectionElementKindSectionKey.Header, headerPath));
				collectionView.ScrollToGroup(targetIndex, animate);

				await AssertEventually(() =>
				{
					var header = native.GetSupplementaryView(UICollectionElementKindSectionKey.Header, headerPath);
					if (header is null)
						return false;

					var bounds = native.Bounds;
					var inset = native.AdjustedContentInset;
					var frame = header.Frame;
					double left = bounds.X + inset.Left;
					double right = bounds.X + bounds.Width - inset.Right;
					double edgeError = rtl ? right - (frame.X + frame.Width) : frame.X - left;
					return frame.Width > 0 && frame.Width < right - left - 1 &&
						left > 1 && right < native.ContentSize.Width - 1 &&
						Math.Abs(edgeError) <= 1;
				}, timeout: 5000, message: "The offscreen group header should align to the logical leading edge without clamping.");
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task FirstScrollToGroupAlignsOffscreenHeaderWithMixedItemHeights(bool animate, bool emptyTarget) =>
			CheckFirstScrollToGroup(animate, emptyTarget, scrollToStart: false);

		[Fact]
		public Task ScrollToStartSupersedesPendingGroupHeaderCorrection() =>
			CheckFirstScrollToGroup(animate: false, emptyTarget: false, scrollToStart: true);

		[Fact]
		public Task ScrollToStartFromScrolledSupersedesGroupHeaderPreflight() =>
			CheckScrollFromScrolledSupersedesGroupHeaderPreflight(useNativeScroll: false);

		[Fact]
		public Task NativeScrollFromScrolledSupersedesGroupHeaderPreflight() =>
			CheckScrollFromScrolledSupersedesGroupHeaderPreflight(useNativeScroll: true);

		[Fact]
		public async Task NativeScrollFromLoadedSupersedesGroupHeaderPreflight()
		{
			SetupBuilder();

			const int targetGroup = 7;
			var groups = Enumerable.Range(0, 16).Select(_ => new[] { "First", "Second", "Third" }).ToArray();
			Action replaceOffset = null;
			var collectionView = new CollectionView
			{
				HeightRequest = 250,
				IsGrouped = true,
				ItemsSource = groups,
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 56, Text = "Item" }),
				GroupHeaderTemplate = new DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 48, Text = "Group header" };
					label.Loaded += (sender, _) =>
					{
						if (ReferenceEquals(((Label)sender).BindingContext, groups[targetGroup]))
							replaceOffset?.Invoke();
					};
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = handler.Controller.CollectionView;
				await AssertEventually(() => native.Window is not null && native.Bounds.Height > 0 &&
					native.NumberOfSections() == groups.Length && native.ContentSize.Height > 2 * native.Bounds.Height);
				using var headerPath = NSIndexPath.FromItemSection(0, targetGroup);
				Assert.Null(native.GetSupplementaryView(UICollectionElementKindSectionKey.Header, headerPath));
				var replacementOffset = new CGPoint(native.ContentOffset.X, 140 - native.AdjustedContentInset.Top);
				replaceOffset = () =>
				{
					replaceOffset = null;
					Assert.Equal(0, handler.Controller.ScrolledNotificationDepth);
					Assert.NotEqual(replacementOffset, native.ContentOffset);
					native.SetContentOffset(replacementOffset, false);
					Assert.Equal(replacementOffset, native.ContentOffset);
				};

				collectionView.ScrollToGroup(targetGroup, animate: false);
				Assert.Null(replaceOffset);
				Assert.Equal(replacementOffset, native.ContentOffset);

				var afterCorrection = new TaskCompletionSource<bool>();
				DispatchQueue.MainQueue.DispatchAsync(() => afterCorrection.SetResult(true));
				await afterCorrection.Task;
				Assert.Equal(replacementOffset, native.ContentOffset);
			});
		}

		async Task CheckScrollFromScrolledSupersedesGroupHeaderPreflight(bool useNativeScroll)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, ReentrantScrollCollectionViewHandler>();
			}));

			const int targetGroup = 7;
			var groups = Enumerable.Range(0, 16).Select(_ => new[] { "First", "Second", "Third" }).ToArray();
			var collectionView = new CollectionView
			{
				HeightRequest = 250,
				IsGrouped = true,
				ItemsSource = groups,
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 56, Text = "Item" }),
				GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 48, Text = "Group header" })
			};

			await CreateHandlerAndAddToWindow<ReentrantScrollCollectionViewHandler>(collectionView, async handler =>
			{
				var native = Assert.IsType<DetachingScrollCollectionView>(handler.Controller.CollectionView);
				await AssertEventually(() => native.Window is not null && native.Bounds.Height > 0 &&
					native.NumberOfSections() == groups.Length && native.ContentSize.Height > 2 * native.Bounds.Height);
				using var headerPath = NSIndexPath.FromItemSection(0, targetGroup);
				native.SetContentOffset(new CGPoint(native.ContentOffset.X, 80 - native.AdjustedContentInset.Top), false);
				native.LayoutIfNeeded();
				Assert.True(native.ContentOffset.Y + native.AdjustedContentInset.Top > 1);
				Assert.Null(native.GetSupplementaryView(UICollectionElementKindSectionKey.Header, headerPath));
				var attributes = native.GetLayoutAttributesForSupplementaryElement(UICollectionElementKindSectionKey.Header, headerPath);
				Assert.NotNull(attributes);
				Assert.False(attributes.Frame.IsEmpty);
				Assert.True(attributes.Frame.Y > native.Bounds.Y + native.Bounds.Height);

				const double nativeReplacementOffset = 140;
				double expectedOffset = useNativeScroll ? nativeReplacementOffset : 0;
				bool requestedReplacement = false;
				bool duringPreflight = false;
				void ReplaceScroll(object sender, ItemsViewScrolledEventArgs args)
				{
					if (!duringPreflight || requestedReplacement)
						return;

					requestedReplacement = true;
					if (useNativeScroll)
					{
						double previousOffset = native.ContentOffset.Y + native.AdjustedContentInset.Top;
						native.SetContentOffset(new CGPoint(native.ContentOffset.X, nativeReplacementOffset - native.AdjustedContentInset.Top), false);
						double replacementOffset = native.ContentOffset.Y + native.AdjustedContentInset.Top;
						Assert.True(Math.Abs(replacementOffset - previousOffset) > 1);
						Assert.InRange(replacementOffset - expectedOffset, -1d, 1d);
					}
					else
						collectionView.ScrollToStart(animate: false);
				}

				collectionView.Scrolled += ReplaceScroll;
				try
				{
					native.AfterNextLayout = () =>
					{
						// Reproduce a synchronous scroll notification from UIKit during layout.
						Assert.True(handler.Controller.IsInScrollLayout);
						duringPreflight = true;
						try
						{
							Assert.IsAssignableFrom<UICollectionViewDelegateFlowLayout>(native.Delegate).Scrolled(native);
						}
						finally
						{
							duringPreflight = false;
						}
					};
					native.SetNeedsLayout();
					collectionView.ScrollToGroup(targetGroup, animate: false);
					Assert.True(requestedReplacement, "The replacement must be requested from Scrolled during preflight.");
					Assert.InRange((double)(native.ContentOffset.Y + native.AdjustedContentInset.Top) - expectedOffset, -1d, 1d);

					var afterCorrection = new TaskCompletionSource<bool>();
					DispatchQueue.MainQueue.DispatchAsync(() => afterCorrection.SetResult(true));
					await afterCorrection.Task;
					Assert.InRange((double)(native.ContentOffset.Y + native.AdjustedContentInset.Top) - expectedOffset, -1d, 1d);
				}
				finally
				{
					native.AfterNextLayout = null;
					collectionView.Scrolled -= ReplaceScroll;
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task PendingGroupHeaderCorrectionMovesViewportOnlyWithoutDrag(bool startDrag) =>
			CheckFirstScrollToGroup(animate: false, emptyTarget: false, scrollToStart: false, startDrag: startDrag);

		[Fact]
		public Task DirectNativeScrollSupersedesPendingGroupHeaderCorrection() =>
			CheckFirstScrollToGroup(animate: false, emptyTarget: false, scrollToStart: false, directNativeScroll: true);

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ReentrantNativeScrollSupersedesGroupHeaderCorrection(bool duringCorrection) =>
			CheckReentrantNativeScrollSupersedesGroupHeaderCorrection(duringCorrection);

		[Fact]
		public Task ThresholdNativeScrollSupersedesGroupHeaderCorrection() =>
			CheckReentrantNativeScrollSupersedesGroupHeaderCorrection(duringCorrection: false, fromThreshold: true);

		[Fact]
		public Task ReentrantNativeScrollInLayoutBeforeQueuedCorrectionSupersedesIt() =>
			CheckReentrantNativeScrollSupersedesGroupHeaderCorrection(duringCorrection: true, layoutBeforeCorrection: true);

		async Task CheckReentrantNativeScrollSupersedesGroupHeaderCorrection(bool duringCorrection, bool fromThreshold = false,
			bool layoutBeforeCorrection = false)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, ReentrantScrollCollectionViewHandler>();
			}));

			var collectionView = new CollectionView
			{
				HeightRequest = 250,
				IsGrouped = true,
				ItemsSource = Enumerable.Range(0, 5).Select(_ => new[] { "First", "Second", "Third" }).ToArray(),
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 56, Text = "Item" }),
				GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 48, Text = "Group header" })
			};

			await CreateHandlerAndAddToWindow<ReentrantScrollCollectionViewHandler>(collectionView, async handler =>
			{
				var native = Assert.IsType<DetachingScrollCollectionView>(handler.Controller.CollectionView);
				using var path = NSIndexPath.FromItemSection(0, 1);
				await AssertEventually(() => native.Window is not null &&
					native.GetSupplementaryView(UICollectionElementKindSectionKey.Header, path) is { Frame.IsEmpty: false });

				var header = native.GetSupplementaryView(UICollectionElementKindSectionKey.Header, path);
				double alignedOffset = header.Frame.Y - native.AdjustedContentInset.Top;
				double replacementOffset = alignedOffset - 64;
				Assert.True(alignedOffset - native.ContentOffset.Y > 64);
				bool replaced = false;
				bool inCorrectionLayout = false;
				double offsetBeforeReplacement = 0;
				double offsetAfterReplacement = 0;
				void ReplaceOffset()
				{
					if (replaced || (duringCorrection
						? !inCorrectionLayout
						: Math.Abs((double)native.ContentOffset.Y - alignedOffset) > 1))
						return;

					replaced = true;
					offsetBeforeReplacement = native.ContentOffset.Y;
					native.SetContentOffset(new CGPoint(native.ContentOffset.X, replacementOffset), false);
					offsetAfterReplacement = native.ContentOffset.Y;
				}

				EventHandler replaceFromThreshold = (_, _) => ReplaceOffset();
				EventHandler<ItemsViewScrolledEventArgs> replaceFromScrolled = (_, _) => ReplaceOffset();
				if (fromThreshold)
				{
					collectionView.RemainingItemsThreshold = int.MaxValue;
					collectionView.RemainingItemsThresholdReached += replaceFromThreshold;
				}
				else
				{
					collectionView.Scrolled += replaceFromScrolled;
				}
				try
				{
					collectionView.ScrollToGroup(1, animate: false);
					if (duringCorrection)
					{
						Assert.False(replaced);
						Assert.InRange((double)native.ContentOffset.Y - alignedOffset, -1d, 1d);
						native.AfterNextLayout = () =>
						{
							// The hook runs after base.LayoutSubviews, inside the controller's layout scope:
							// either the queued correction's layout or one UIKit runs before it.
							if (!handler.Controller.IsInScrollLayout ||
								native.Delegate is not UICollectionViewDelegateFlowLayout delegator ||
								native.GetSupplementaryView(UICollectionElementKindSectionKey.Header, path) is not { Frame.IsEmpty: false } currentHeader)
								return;

							replacementOffset = (double)(currentHeader.Frame.Y - native.AdjustedContentInset.Top) - 64;
							if (Math.Abs((double)native.ContentOffset.Y - replacementOffset) < 1)
								replacementOffset -= 32;

							inCorrectionLayout = true;
							try
							{
								delegator.Scrolled(native);
							}
							finally
							{
								inCorrectionLayout = false;
							}
						};
						native.SetNeedsLayout();
						if (layoutBeforeCorrection)
						{
							// UIKit can run its layout pass before the queued correction.
							native.LayoutIfNeeded();
							Assert.True(replaced, "The native replacement must occur in the layout before the queued correction.");
						}
					}
					else
					{
						Assert.True(replaced, "The native replacement must occur inside the initial scroll callback.");
						Assert.InRange((double)native.ContentOffset.Y - replacementOffset, -1d, 1d);
					}

					var afterCorrection = new TaskCompletionSource<bool>();
					DispatchQueue.MainQueue.DispatchAsync(() => afterCorrection.SetResult(true));
					await afterCorrection.Task;
					Assert.True(replaced, "The native replacement must occur before the queued correction returns.");
					Assert.True(Math.Abs(offsetAfterReplacement - offsetBeforeReplacement) > 1);
					Assert.InRange(offsetAfterReplacement - replacementOffset, -1d, 1d);
					Assert.InRange((double)native.ContentOffset.Y - replacementOffset, -1d, 1d);
					Assert.NotNull(native.GetSupplementaryView(UICollectionElementKindSectionKey.Header, path));
				}
				finally
				{
					native.AfterNextLayout = null;
					collectionView.Scrolled -= replaceFromScrolled;
					collectionView.RemainingItemsThresholdReached -= replaceFromThreshold;
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReentrantScrollToGroupCompletesNewerHeaderCorrection(bool fromProvisionalHeaderLoaded)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, ReentrantScrollCollectionViewHandler>();
			}));

			const int targetGroup = 2;
			const int offscreenGroup = 7;
			var groups = Enumerable.Range(0, 10).Select(_ => new[] { "First", "Second" }).ToArray();
			Action requestFromLoaded = null;
			var collectionView = new CollectionView
			{
				HeightRequest = 300,
				IsGrouped = true,
				ItemsSource = groups,
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40, Text = "Item" }),
				GroupHeaderTemplate = new DataTemplate(() =>
				{
					var header = new Label { HeightRequest = 32, Text = "Group header" };
					if (fromProvisionalHeaderLoaded)
						header.Loaded += (sender, _) =>
						{
							if (ReferenceEquals(((Label)sender).BindingContext, groups[offscreenGroup]))
								requestFromLoaded?.Invoke();
						};
					return header;
				})
			};

			await CreateHandlerAndAddToWindow<ReentrantScrollCollectionViewHandler>(collectionView, async handler =>
			{
				var native = Assert.IsType<DetachingScrollCollectionView>(handler.Controller.CollectionView);
				var headerKind = UICollectionElementKindSectionKey.Header;
				using var firstPath = NSIndexPath.FromItemSection(0, 1);
				using var targetPath = NSIndexPath.FromItemSection(0, targetGroup);
				using var offscreenPath = NSIndexPath.FromItemSection(0, offscreenGroup);
				await AssertEventually(() => native.Window is not null &&
					native.GetSupplementaryView(headerKind, firstPath) is { Frame.IsEmpty: false } &&
					native.GetSupplementaryView(headerKind, targetPath) is { Frame.IsEmpty: false });
				double firstOffset = native.GetSupplementaryView(headerKind, firstPath).Frame.Y - native.AdjustedContentInset.Top;
				Assert.True(firstOffset - native.ContentOffset.Y > 1);

				bool requested = false;
				double TargetOffset()
				{
					var header = native.GetSupplementaryView(headerKind, targetPath);
					Assert.NotNull(header);
					return header.Frame.Y - native.AdjustedContentInset.Top;
				}

				void ScrollToNewerGroup()
				{
					requestFromLoaded = null;
					requested = true;
					Assert.True(TargetOffset() - native.ContentOffset.Y > 1);
					native.AfterNextLayout = () =>
					{
						// An ordinary layout notification is not a replacement for the newer group request.
						Assert.True(handler.Controller.IsInScrollLayout);
						Assert.IsAssignableFrom<UICollectionViewDelegateFlowLayout>(native.Delegate).Scrolled(native);
					};
					native.SetNeedsLayout();
					collectionView.ScrollToGroup(targetGroup, animate: false);
					Assert.Null(native.AfterNextLayout);

					native.AfterNextLayout = () =>
					{
						// Model a self-sizing alignment error without replacing the managed request.
						Assert.True(handler.Controller.IsInScrollLayout);
						native.SetContentOffset(new CGPoint(native.ContentOffset.X, TargetOffset() - 32), false);
					};
					native.SetNeedsLayout();
					handler.Controller.LayoutGroupHeaderIfNeeded(native);
				}

				void ReplaceFromScrolled(object sender, ItemsViewScrolledEventArgs args)
				{
					if (!requested && Math.Abs((double)native.ContentOffset.Y - firstOffset) <= 1)
						ScrollToNewerGroup();
				}

				if (fromProvisionalHeaderLoaded)
				{
					Assert.Null(native.GetSupplementaryView(headerKind, offscreenPath));
					var estimate = native.GetLayoutAttributesForSupplementaryElement(headerKind, offscreenPath);
					Assert.NotNull(estimate);
					Assert.True(estimate.Frame.Y > native.Bounds.Y + native.Bounds.Height);
					requestFromLoaded = ScrollToNewerGroup;
				}
				else
				{
					collectionView.Scrolled += ReplaceFromScrolled;
				}

				try
				{
					collectionView.ScrollToGroup(fromProvisionalHeaderLoaded ? offscreenGroup : 1, animate: false);
					Assert.True(requested, fromProvisionalHeaderLoaded
						? "The newer request must occur inside the provisional header's Loaded callback."
						: "The newer request must occur inside Scrolled.");
					Assert.Null(native.AfterNextLayout);
					Assert.InRange((double)native.ContentOffset.Y - TargetOffset(), -33d, -31d);

					var afterCorrection = new TaskCompletionSource<bool>();
					DispatchQueue.MainQueue.DispatchAsync(() => afterCorrection.SetResult(true));
					await afterCorrection.Task;
					Assert.InRange((double)native.ContentOffset.Y - TargetOffset(), -1d, 1d);
				}
				finally
				{
					native.AfterNextLayout = null;
					requestFromLoaded = null;
					collectionView.Scrolled -= ReplaceFromScrolled;
				}
			});
		}

		// Foundation returns one native NSIndexPath per index, and .NET one managed wrapper per native object, so the path a
		// scroll request resolves to can be the very instance the app holds.
		[Fact]
		public async Task ScrollToDoesNotDisposeAnIndexPathTheAppHolds()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				HeightRequest = 250,
				ItemsSource = Enumerable.Range(0, 50).Select(i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 56 }),
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var nativeView = handler.Controller.CollectionView;
				await AssertEventually(() => nativeView.Window is not null && nativeView.IndexPathsForVisibleItems.Length > 0);

				using var itemPath = NSIndexPath.FromItemSection(30, 0);
				collectionView.ScrollTo(30, animate: false);

				Assert.NotEqual(IntPtr.Zero, (IntPtr)itemPath.Handle);
				await AssertEventually(() => nativeView.IndexPathsForVisibleItems.Any(path => path.Equals(itemPath)),
					message: "The scrolled-to item must be found through the index path the app holds.");
			});
		}

		[Theory]
		[InlineData(0, true, false, false)]
		[InlineData(12, true, false, false)]
		[InlineData(12, false, false, false)]
		[InlineData(12, false, true, false)]
		[InlineData(12, false, true, true)]
		public async Task UnavailableGroupHeaderDoesNotStopAnimatedItemScroll(int unavailableGroup, bool collapsed, bool collapseOnLoaded,
			bool child)
		{
			SetupBuilder();

			const int targetGroup = 7;
			var groups = Enumerable.Range(0, 16).Select(_ => new[] { "First", "Second", "Third" }).ToArray();
			bool unavailableHeaderLoaded = false;
			var collectionView = new CollectionView
			{
				HeightRequest = 250,
				IsGrouped = true,
				ItemsSource = groups,
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 56, Text = "Item" }),
				GroupHeaderTemplate = new DataTemplate(() =>
				{
					var header = new Label
					{
						IsVisible = !collapsed,
						HeightRequest = collapsed ? -1 : collapseOnLoaded ? 48 : 0,
						Text = "Group header"
					};
					if (collapseOnLoaded)
					{
						header.Loaded += (sender, _) =>
						{
							var label = (Label)sender;
							if (ReferenceEquals(label.BindingContext, groups[unavailableGroup]))
							{
								unavailableHeaderLoaded = true;
								label.IsVisible = false;
							}
						};
					}
					return child ? new VerticalStackLayout { Children = { header } } : header;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var nativeView = handler.Controller.CollectionView;
				using var firstHeaderPath = NSIndexPath.FromItemSection(0, 0);
				await AssertEventually(() =>
					nativeView.Window is not null &&
					nativeView.GetSupplementaryView(UICollectionElementKindSectionKey.Header, firstHeaderPath)?.Frame.IsEmpty == !collapseOnLoaded);

				using var headerPath = NSIndexPath.FromItemSection(0, unavailableGroup);
				if (unavailableGroup != 0)
				{
					Assert.Null(nativeView.GetSupplementaryView(UICollectionElementKindSectionKey.Header, headerPath));
					var estimate = nativeView.GetLayoutAttributesForSupplementaryElement(UICollectionElementKindSectionKey.Header, headerPath);
					Assert.NotNull(estimate);
					Assert.False(estimate.Frame.IsEmpty);
					Assert.True(estimate.Frame.Y > nativeView.Bounds.Y + nativeView.Bounds.Height);
				}

				var initialOffset = nativeView.ContentOffset;
				collectionView.ScrollToGroup(unavailableGroup, animate: false);
				if (collapseOnLoaded)
					Assert.True(unavailableHeaderLoaded, "Preflight must load the provisional offscreen header.");
				Assert.Equal(initialOffset, nativeView.ContentOffset);

				using var itemPath = NSIndexPath.FromItemSection(0, targetGroup);
				Assert.Null(nativeView.CellForItem(itemPath));
				collectionView.ScrollTo(0, groupIndex: targetGroup, animate: true);
				var request = handler.Controller.CurrentScrollRequest;
				if (collapseOnLoaded)
				{
					Assert.Null(nativeView.GetSupplementaryView(UICollectionElementKindSectionKey.Header, headerPath));
					unavailableHeaderLoaded = false;
				}
				collectionView.ScrollToGroup(unavailableGroup, animate: false);
				if (collapseOnLoaded)
					Assert.True(unavailableHeaderLoaded, "The second preflight must load the provisional offscreen header.");
				Assert.Equal(request, handler.Controller.CurrentScrollRequest);

				await AssertEventually(() => nativeView.IndexPathsForVisibleItems.Any(path => path.Equals(itemPath)),
					timeout: 5000, message: "An unavailable group header must not stop the earlier item animation.");
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ScrollToGroupAlignsHeaderOfValueTypeGroup(bool animate) =>
			CheckFirstScrollToGroup(animate, emptyTarget: false, scrollToStart: false, useValueTypeGroups: true);

		[Fact]
		public Task ScrollToGroupAlignsHeaderMadeVisibleWhenHandlerAttaches() =>
			CheckFirstScrollToGroup(animate: false, emptyTarget: false, scrollToStart: false, visibleOnHandlerAttached: true);

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ScrollToGroupAlignsHeaderMadeVisibleWhenLoaded(bool child) =>
			CheckFirstScrollToGroup(animate: false, emptyTarget: false, scrollToStart: false, visibleOnLoaded: true,
				loadedOnChild: child);

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ScrollToGroupLoadsSiblingAfterLoadedMutatesChildren(bool addSibling, bool removeFirst)
		{
			SetupBuilder();

			const int targetIndex = 7;
			var groups = Enumerable.Range(0, 16)
				.Select(_ => new[] { "First", "Second", "Third" })
				.ToArray();
			bool mutated = false;
			bool showedSibling = false;

			// The preflight measures a fresh header, but the realized header can be a recycled one that
			// is already loaded and only rebinds to the target group, so Loaded alone never fires for it.
			// The root's BindingContextChanged is raised after the context reached all of its children,
			// so the action can change them there.
			void WhenLoadedForTarget(VisualElement root, VisualElement element, Action action)
			{
				bool applied = false;
				void TryApply()
				{
					if (!applied && element.IsLoaded && ReferenceEquals(element.BindingContext, groups[targetIndex]))
					{
						applied = true;
						action();
					}
				}

				element.Loaded += (_, _) => TryApply();
				root.BindingContextChanged += (_, _) => TryApply();
			}

			var collectionView = new CollectionView
			{
				HeightRequest = 320,
				IsGrouped = true,
				ItemsSource = groups,
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 56, Text = "Item" }),
				GroupHeaderTemplate = new DataTemplate(() =>
				{
					var first = new BoxView { HeightRequest = 0 };
					var sibling = new Label { HeightRequest = 48, Text = "Group header", IsVisible = false };
					var layout = new VerticalStackLayout { Children = { first } };
					if (!addSibling)
						layout.Children.Add(sibling);

					WhenLoadedForTarget(layout, first, () =>
					{
						mutated = true;
						if (addSibling)
							layout.Children.Add(sibling);
						if (removeFirst)
							layout.Children.Remove(first);
					});
					WhenLoadedForTarget(layout, sibling, () =>
					{
						showedSibling = true;
						sibling.IsVisible = true;
					});
					return layout;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var nativeView = handler.Controller.CollectionView;
				await AssertEventually(() => nativeView.Window is not null && nativeView.Bounds.Height > 0 &&
					nativeView.NumberOfSections() == groups.Length);
				var headerPath = NSIndexPath.FromItemSection(0, targetIndex);
				Assert.Null(nativeView.GetSupplementaryView(UICollectionElementKindSectionKey.Header, headerPath));

				collectionView.ScrollToGroup(targetIndex, animate: false);
				Assert.True(mutated);
				Assert.True(showedSibling);

				await AssertEventually(() =>
				{
					var header = nativeView.GetSupplementaryView(UICollectionElementKindSectionKey.Header, headerPath);
					return header is not null &&
						header.Frame.Height > 0 &&
						Math.Abs((double)(header.Frame.Y - nativeView.AdjustedContentInset.Top - nativeView.ContentOffset.Y)) <= 1;
				}, timeout: 5000, message: "The sibling revealed during Loaded should contribute to the provisional header and remain aligned.");
			});
		}

		async Task CheckFirstScrollToGroup(bool animate, bool emptyTarget, bool scrollToStart, bool? startDrag = null,
			bool useValueTypeGroups = false, bool directNativeScroll = false, bool visibleOnHandlerAttached = false,
			bool visibleOnLoaded = false, bool loadedOnChild = false)
		{
			if (startDrag.HasValue)
			{
				EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				{
					RegisterCommonHandlers(handlers);
					handlers.AddHandler<CollectionView, ReentrantScrollCollectionViewHandler>();
				}));
			}
			else
			{
				SetupBuilder();
			}

			const int targetIndex = 7;
			var groups = Enumerable.Range(0, 16)
				.Select(index => emptyTarget && index == targetIndex
					? Array.Empty<double>()
					: new[] { 56d, 96d, 144d, 56d, 96d })
				.ToList();
			var collectionView = new CollectionView
			{
				HeightRequest = 320,
				IsGrouped = true,
				ItemsSource = useValueTypeGroups ? groups.Select(group => new ArraySegment<double>(group)).ToList() : groups,
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label { Text = "Item" };
					label.SetBinding(VisualElement.HeightRequestProperty, ".");
					return label;
				}),
				GroupHeaderTemplate = new DataTemplate(() =>
				{
					var header = new Label { HeightRequest = 48, Text = "Group header", IsVisible = !visibleOnHandlerAttached && !visibleOnLoaded };
					if (visibleOnHandlerAttached)
						header.HandlerChanged += static (sender, _) =>
						{
							var label = (Label)sender;
							if (label.Handler is not null)
								label.IsVisible = true;
						};
					if (visibleOnLoaded)
						header.Loaded += static (sender, _) =>
						{
							var label = (Label)sender;
							label.IsVisible = true;
						};
					return loadedOnChild ? new VerticalStackLayout { Children = { header } } : header;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var nativeView = handler.Controller.CollectionView;
				await AssertEventually(() => nativeView.Window is not null &&
					nativeView.Bounds.Height > 0 && nativeView.NumberOfSections() == groups.Count);
				var headerPath = NSIndexPath.FromItemSection(0, targetIndex);
				Assert.Null(nativeView.GetSupplementaryView(UICollectionElementKindSectionKey.Header, headerPath));
				Assert.Equal(emptyTarget ? 0 : 5, (int)nativeView.NumberOfItemsInSection(targetIndex));
				double initialOffset = nativeView.ContentOffset.Y;

				if (animate)
					collectionView.ScrollToGroup(((System.Collections.IList)collectionView.ItemsSource)[targetIndex], animate: true);
				else
					collectionView.ScrollToGroup(targetIndex, animate: false);

				if (startDrag.HasValue)
				{
					var layoutView = Assert.IsType<DetachingScrollCollectionView>(nativeView);
					double offsetBeforeCorrection = 0;
					string offsetChangeStack = null;
					layoutView.AfterNextLayout = () =>
					{
						// Induce a known alignment error during self-sizing, where NativeScrolled
						// leaves the queued correction alone. Do not scroll after DraggingStarted.
						Assert.True(handler.Controller.IsInScrollLayout);
						var header = nativeView.GetSupplementaryView(UICollectionElementKindSectionKey.Header, headerPath);
						Assert.NotNull(header);
						var alignedOffset = (double)(header.Frame.Y - nativeView.AdjustedContentInset.Top);
						nativeView.SetContentOffset(new CGPoint(nativeView.ContentOffset.X, alignedOffset - 64), false);
						offsetBeforeCorrection = nativeView.ContentOffset.Y;
						Assert.InRange(offsetBeforeCorrection - alignedOffset, -65d, -63d);
					};
					nativeView.SetNeedsLayout();
					handler.Controller.LayoutGroupHeaderIfNeeded(nativeView);
					Assert.Null(layoutView.AfterNextLayout);

					if (startDrag.Value)
					{
						// The induced offset reveals rows above the header that UIKit self-sizes in the same layout pass,
						// moving the offset to keep the visible content in place. That happens before the drag, so the
						// drag must not move the viewport from where it is when the drag starts.
						var headerBeforeDrag = nativeView.GetLayoutAttributesForSupplementaryElement(UICollectionElementKindSectionKey.Header, headerPath)?.Frame;
						Assert.NotNull(headerBeforeDrag);
						var offsetBeforeDrag = (double)nativeView.ContentOffset.Y;
						var alignedOffsetBeforeDrag = (double)(headerBeforeDrag.Value.Y - nativeView.AdjustedContentInset.Top);
						// Otherwise the pending correction would have nothing to move, and the assertion below couldn't fail.
						Assert.True(Math.Abs(offsetBeforeDrag - alignedOffsetBeforeDrag) > 1,
							$"The header should still be misaligned when the drag starts. Offset: {offsetBeforeCorrection} -> {offsetBeforeDrag}, aligned: {alignedOffsetBeforeDrag}.");
						var contentHeightBeforeDrag = (double)nativeView.ContentSize.Height;
						using var offsetObserver = nativeView.AddObserver("contentOffset", NSKeyValueObservingOptions.New, _ =>
						{
							if (offsetChangeStack is null && Math.Abs((double)nativeView.ContentOffset.Y - offsetBeforeDrag) > 1)
								offsetChangeStack = $"{nativeView.ContentOffset.Y}:{Environment.NewLine}{string.Join(Environment.NewLine, NSThread.NativeCallStack.Take(40))}";
						});
						Assert.IsAssignableFrom<UICollectionViewDelegateFlowLayout>(nativeView.Delegate).DraggingStarted(nativeView);
						var offsetAfterDrag = (double)nativeView.ContentOffset.Y;
						var afterCorrection = new TaskCompletionSource<bool>();
						DispatchQueue.MainQueue.DispatchAsync(() => afterCorrection.SetResult(true));
						await afterCorrection.Task;
						var offsetChange = (double)nativeView.ContentOffset.Y - offsetBeforeDrag;
						var headerAfterCorrection = nativeView.GetLayoutAttributesForSupplementaryElement(UICollectionElementKindSectionKey.Header, headerPath)?.Frame.Y;
						Assert.True(Math.Abs(offsetChange) <= 1,
							$"The viewport moved by {offsetChange} after the drag started. Offset: {offsetBeforeCorrection} -> {offsetBeforeDrag} before the drag -> {offsetAfterDrag} after DraggingStarted -> {nativeView.ContentOffset.Y}. Header: {headerBeforeDrag.Value.Y} -> {headerAfterCorrection}, " +
							$"content height: {contentHeightBeforeDrag} -> {nativeView.ContentSize.Height}, tracking: {nativeView.Tracking}, dragging: {nativeView.Dragging}. " +
							$"First move to {offsetChangeStack ?? "(not observed)"}");
						return;
					}
				}

				if (scrollToStart || directNativeScroll)
				{
					double requestedOffset = nativeView.ContentOffset.Y;
					Assert.True(requestedOffset - initialOffset > (double)nativeView.Bounds.Height);
					double expectedOffset = -nativeView.AdjustedContentInset.Top;
					if (directNativeScroll)
					{
						nativeView.LayoutIfNeeded();
						var header = nativeView.GetSupplementaryView(UICollectionElementKindSectionKey.Header, headerPath);
						Assert.NotNull(header);
						Assert.False(header.Frame.IsEmpty);
						expectedOffset = (double)(header.Frame.Y - nativeView.AdjustedContentInset.Top) - 64;
						nativeView.SetContentOffset(new CGPoint(nativeView.ContentOffset.X, expectedOffset), false);
						Assert.NotNull(nativeView.GetSupplementaryView(UICollectionElementKindSectionKey.Header, headerPath));

						// The new offset reveals rows that UIKit self-sizes in the next layout pass, and UIKit
						// moves the offset to keep the visible rows in place. Only the queued correction
						// must not move it after that.
						nativeView.LayoutIfNeeded();
						expectedOffset = (double)nativeView.ContentOffset.Y;
					}
					else
					{
						collectionView.ScrollToStart(animate: false);
					}

					// Observe the offset after the earlier header request's queued correction could run.
					var afterCorrection = new TaskCompletionSource<bool>();
					DispatchQueue.MainQueue.DispatchAsync(() => afterCorrection.SetResult(true));
					await afterCorrection.Task;
					Assert.InRange((double)nativeView.ContentOffset.Y - expectedOffset, -1d, 1d);
					if (directNativeScroll)
					{
						var header = nativeView.GetLayoutAttributesForSupplementaryElement(UICollectionElementKindSectionKey.Header, headerPath);
						Assert.NotNull(header);
						Assert.True((double)(header.Frame.Y - nativeView.AdjustedContentInset.Top - nativeView.ContentOffset.Y) > 1,
							"The superseded correction must not align the header with the top of the viewport.");
					}
					return;
				}

				await AssertEventually(() =>
				{
					var header = nativeView.GetSupplementaryView(UICollectionElementKindSectionKey.Header, headerPath);
					double offset = nativeView.ContentOffset.Y;
					return header is not null &&
						offset - initialOffset > (double)nativeView.Bounds.Height &&
						Math.Abs((double)(header.Frame.Y - nativeView.AdjustedContentInset.Top) - offset) <= 1;
				}, timeout: 5000, message: "The first jump should align the target group's realized header with the top of the viewport.");
			});
		}

		[Fact]
		public async Task RemainingItemsThresholdLoadsPagesWhileScrolling()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					RegisterCommonHandlers(handlers);
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					handlers.AddHandler<Image, ImageHandler>();
				});
			});

			var items = new ObservableCollection<string>(Enumerable.Range(0, 10).Select(i => $"Item {i}"));
			int pageCount = 0;
			bool commandRunning = false;
			bool reentered = false;
			var collectionView = new CollectionView
			{
				HeightRequest = 450,
				WidthRequest = 300,
				ItemsSource = items,
				RemainingItemsThreshold = 5,
				ItemTemplate = new DataTemplate(() =>
				{
					var grid = new Grid
					{
						Padding = 10,
						RowDefinitions = new RowDefinitionCollection { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
						ColumnDefinitions = new ColumnDefinitionCollection { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }
					};
					var image = new Image { Source = "white.png", Aspect = Aspect.AspectFill, HeightRequest = 60, WidthRequest = 60 };
					Grid.SetRowSpan(image, 2);
					var name = new Label { FontAttributes = FontAttributes.Bold };
					name.SetBinding(Label.TextProperty, ".");
					var location = new Label { Text = "Location", FontAttributes = FontAttributes.Italic, VerticalOptions = LayoutOptions.End };
					grid.Add(image);
					grid.Add(name, 1, 0);
					grid.Add(location, 1, 1);
					return grid;
				})
			};

			collectionView.RemainingItemsThresholdReachedCommand = new Command(() =>
			{
				if (commandRunning)
				{
					reentered = true;
					return;
				}

				if (pageCount >= 4)
					return;

				commandRunning = true;
				try
				{
					for (int i = 0; i < 10; i++)
						items.Add($"Item {items.Count}");

					pageCount++;
				}
				finally
				{
					commandRunning = false;
				}
			});

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await Task.Delay(200);

				for (int step = 0; step < 500; step++)
				{
					bool finished = await InvokeOnMainThreadAsync(() =>
					{
						var nativeView = handler.Controller.CollectionView;
						var maxOffset = Math.Max(0, nativeView.ContentSize.Height - nativeView.Bounds.Height);
						var nextOffset = Math.Min((double)nativeView.ContentOffset.Y + 10, maxOffset);
						nativeView.SetContentOffset(new CGPoint(nativeView.ContentOffset.X, nextOffset), false);
						return items.Count >= 50;
					});

					if (finished)
						break;

					await Task.Delay(20);
				}

				await InvokeOnMainThreadAsync(() =>
				{
					Assert.False(reentered, "The threshold command was invoked again before its previous invocation completed.");
					Assert.Equal(4, pageCount);
					Assert.Equal(50, items.Count);
					Assert.Equal(50, (int)handler.Controller.CollectionView.NumberOfItemsInSection(0));
				});
			});
		}

		[Fact(DisplayName = "Changing Grid Span Only Binds Visible Items")]
		public async Task ChangingGridSpanOnlyBindsVisibleItems()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					RegisterCommonHandlers(handlers);
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				});
			});

			const double itemHeight = 200;
			const double collectionViewHeight = 600;
			int maxBoundIndex = -1;

			var layout = new GridItemsLayout(1, ItemsLayoutOrientation.Vertical);
			var collectionView = new CollectionView
			{
				HeightRequest = collectionViewHeight,
				WidthRequest = 300,
				ItemsLayout = layout,
				ItemsSource = Enumerable.Range(0, 200).ToList(),
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label { HeightRequest = itemHeight };
					label.BindingContextChanged += (_, _) =>
					{
						if (label.BindingContext is int index)
							maxBoundIndex = Math.Max(maxBoundIndex, index);
					};
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertEventually(() => handler.Controller.CollectionView.VisibleCells.Length > 0,
					message: "The CollectionView did not render any cells.");

				await InvokeOnMainThreadAsync(() =>
				{
					maxBoundIndex = -1;
					layout.Span = 3;
				});

				await Task.Delay(500);

				await InvokeOnMainThreadAsync(() =>
				{
					// Only the visible rows (plus a small buffer) should be bound. With the previous
					// hardcoded 30pt estimate UIKit bound ~collectionViewHeight / 30 rows of items.
					var visibleRows = (int)Math.Ceiling(collectionViewHeight / itemHeight);
					var maxAllowedIndex = (visibleRows + 2) * layout.Span;

					Assert.InRange(maxBoundIndex, 0, maxAllowedIndex - 1);
				});
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task ScrolledSourceChangeUsesCurrentSourceForThreshold(bool replaceSource)
		{
			SetupBuilder();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 10).Select(i => $"Item {i}"));
			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				WidthRequest = 300,
				ItemsSource = items,
				RemainingItemsThreshold = 5,
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40 })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				var controller = handler.Controller;
				var nativeView = controller.CollectionView;
				var originalSource = controller.ItemsSource;
				var nativeDelegate = nativeView.Delegate;
				var scrolledCount = 0;
				var thresholdCount = 0;

				collectionView.Scrolled += (_, _) =>
				{
					scrolledCount++;
					if (replaceSource)
						collectionView.ItemsSource = new ObservableCollection<string>(items);
					else
						items.Add("Added item");
				};
				collectionView.RemainingItemsThresholdReached += (_, _) => thresholdCount++;

				// Isolate the callback under test from UIKit scrolls caused by the source update.
				nativeView.Delegate = null;
				try
				{
					using var delegator = new ThresholdTestDelegator(nativeView.CollectionViewLayout, controller);
					delegator.Scrolled(nativeView);

					Assert.Equal(1, scrolledCount);
					if (replaceSource)
					{
						Assert.NotSame(originalSource, controller.ItemsSource);
						Assert.Equal(0, thresholdCount);
					}
					else
					{
						Assert.Same(originalSource, controller.ItemsSource);
						Assert.Equal(11, controller.ItemsSource.ItemCount);
						Assert.Equal(1, thresholdCount);
					}
				}
				finally
				{
					nativeView.Delegate = nativeDelegate;
				}
			});
		}

		class ThresholdTestDelegator : ItemsViewDelegator2<ReorderableItemsView, ItemsViewController2<ReorderableItemsView>>
		{
			public ThresholdTestDelegator(UICollectionViewLayout layout, ItemsViewController2<ReorderableItemsView> controller)
				: base(layout, controller)
			{
			}

			protected override (bool VisibleItems, int First, int Center, int Last) GetVisibleItemsIndex()
				=> (true, 0, 4, 9);
		}

		[Theory(DisplayName = "Scrolled always calls custom visible-item hooks")]
		[InlineData("nothing")]
		[InlineData("a Scrolled handler")]
		[InlineData("an OnScrolled override")]
		[InlineData("RemainingItemsThreshold")]
		public async Task ScrolledCallsCustomVisibleItemsIndex(string user)
		{
			SetupBuilder();

			var collectionView = user == "an OnScrolled override" ? new CollectionViewOverridingOnScrolled() : new CollectionView();
			collectionView.HeightRequest = 200;
			collectionView.WidthRequest = 300;
			collectionView.ItemsSource = Enumerable.Range(0, 10).Select(i => $"Item {i}").ToList();
			collectionView.ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40 });
			if (user == "a Scrolled handler")
				collectionView.Scrolled += (_, _) => { };
			if (user == "RemainingItemsThreshold")
				collectionView.RemainingItemsThreshold = 5;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				var nativeView = handler.Controller.CollectionView;
				using var delegator = new VisibleItemsCountingDelegator(nativeView.CollectionViewLayout, handler.Controller);

				delegator.Scrolled(nativeView);

				Assert.Equal(1, delegator.VisibleItemsLookups);
			});
		}

		[Fact]
		public async Task ScrolledCallsCustomVisibleItemsIndexPath()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				WidthRequest = 300,
				ItemsSource = new[] { "Item" },
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40 })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				var nativeView = handler.Controller.CollectionView;
				using var delegator = new VisibleIndexPathsCountingDelegator(nativeView.CollectionViewLayout, handler.Controller);

				delegator.Scrolled(nativeView);

				Assert.Equal(1, delegator.VisibleItemsLookups);
			});
		}

		// A hidden or unsized legacy CollectionView still gets cells prepared (for example by the focus system), and
		// UIKit then passes the layout's invalidation context straight to invalidateLayoutWithContext:, which throws for nil.
		[Fact]
		public async Task LegacyLayoutReturnsFlowInvalidationContextForPreferredItemAttributesWhileUnsized()
		{
			await InvokeOnMainThreadAsync(() =>
			{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
				var layout = new ListViewLayout(new LinearItemsLayout(ItemsLayoutOrientation.Vertical), ItemSizingStrategy.MeasureAllItems);
#pragma warning restore CS0618
				using var collectionView = new UICollectionView(CGRect.Empty, layout);
				using var indexPath = NSIndexPath.FromItemSection(0, 0);
				using var originalAttributes = UICollectionViewLayoutAttributes.CreateForCell(indexPath);
				using var preferredAttributes = UICollectionViewLayoutAttributes.CreateForCell(indexPath);
				preferredAttributes.Frame = new CGRect(0, 0, 100, 40);

				Assert.True(layout.ShouldInvalidateLayout(preferredAttributes, originalAttributes));
				var context = layout.GetInvalidationContext(preferredAttributes, originalAttributes);

				Assert.IsAssignableFrom<UICollectionViewFlowLayoutInvalidationContext>(context);
				layout.InvalidateLayout(context);
			});
		}

		[Fact]
		public async Task ScrolledCallsLegacyVisibleItemsHooks()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView();
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
				using var layout = new ListViewLayout(new LinearItemsLayout(ItemsLayoutOrientation.Vertical), ItemSizingStrategy.MeasureAllItems);
				using var controller = new StructuredItemsViewController<CollectionView>(collectionView, layout);
#pragma warning restore CS0618
				using var delegator = new LegacyVisibleItemsCountingDelegator(layout, controller);
				using var scrollView = new UIScrollView();

				delegator.Scrolled(scrollView);

				Assert.Equal(1, delegator.VisibleItemsLookups);
				Assert.Equal(1, delegator.VisibleIndexPathLookups);
			});
		}

		// The legacy delegators skip the visible items while nothing listens, like ItemsViewDelegator2. The first Scrolled
		// event a handler gets still measures its deltas from the scroll before, and the remaining items threshold, which
		// needs the visible items, is still reached.
		[Theory(DisplayName = "Legacy Scrolled notifies after scrolls nothing listened to")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LegacyScrolledNotifiesAfterScrollsNothingListenedTo(bool useThreshold)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var collectionView = new CollectionView
			{
				HeightRequest = 400,
				WidthRequest = 300,
				ItemsSource = Enumerable.Range(0, 100).Select(i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40 }),
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var nativeView = handler.Controller.CollectionView;
				var delegator = Assert.IsType<ReorderableItemsViewDelegator<ReorderableItemsView, ReorderableItemsViewController<ReorderableItemsView>>>(nativeView.Delegate);
#pragma warning restore CS0618
				Assert.True(delegator.CanSkipVisibleItems);
				await AssertEventually(() => nativeView.VisibleCells.Length > 0, message: "The items should be laid out.");

				nativeView.SetContentOffset(new CGPoint(0, 500), false);

				if (useThreshold)
				{
					int reached = 0;
					collectionView.RemainingItemsThreshold = 5;
					collectionView.RemainingItemsThresholdReached += (_, _) => reached++;
					// UIKit updates the visible cells when it lays out, after the offset changes.
					var end = nativeView.ContentSize.Height - nativeView.Bounds.Height;
					nativeView.SetContentOffset(new CGPoint(0, end - 1), false);
					nativeView.LayoutIfNeeded();
					nativeView.SetContentOffset(new CGPoint(0, end), false);

					Assert.True(reached > 0, "The remaining items threshold should be reached at the end.");
					return;
				}

				// Without anything listening, Scrolled allocates at most the array of visible cells it checks.
				delegator.Scrolled(nativeView);
				long before = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < 100; i++)
					delegator.Scrolled(nativeView);
				long allocatedPerScroll = (GC.GetAllocatedBytesForCurrentThread() - before) / 100;
				Assert.True(allocatedPerScroll <= 32 + 8 * nativeView.VisibleCells.Length,
					$"Scrolled allocated {allocatedPerScroll} bytes per call without anything listening.");

				ItemsViewScrolledEventArgs scrolled = null;
				collectionView.Scrolled += (_, e) => scrolled = e;
				nativeView.SetContentOffset(new CGPoint(0, 600), false);

				Assert.NotNull(scrolled);
				Assert.Equal(600 + (double)nativeView.ContentInset.Top, scrolled.VerticalOffset, 3);
				Assert.Equal(100, scrolled.VerticalDelta, 3);
				Assert.True(scrolled.FirstVisibleItemIndex >= 0 && scrolled.LastVisibleItemIndex >= 0);
			});
		}

		// The deltas of the first Scrolled event a handler gets are measured from the scroll before, which Scrolled skips
		// the visible items for when nothing listens. Whether an item was visible then still counts: Scrolled reports
		// offsets of 0 while none is.
		[Theory(DisplayName = "Scrolled measures deltas from scrolls nothing listened to")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ScrolledMeasuresDeltasFromScrollsNothingListenedTo(bool onlyHeaderVisible)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				if (onlyHeaderVisible)
					handlers.AddHandler<CollectionView, CachedCellCollectionViewHandler>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
			}));

			var collectionView = new CollectionView
			{
				HeightRequest = 400,
				WidthRequest = 300,
				ItemsSource = Enumerable.Range(0, 100).Select(i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40 }),
				Header = onlyHeaderVisible ? new BoxView { HeightRequest = 2000 } : null,
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var nativeView = handler.Controller.CollectionView;
				var delegator = Assert.IsAssignableFrom<ItemsViewDelegator2<ReorderableItemsView, ReorderableItemsViewController2<ReorderableItemsView>>>(nativeView.Delegate);
				Assert.True(delegator.CanSkipVisibleItems);
				// The first layout can still use the header's estimated size and show items below it. UIKit's visible cells
				// can also include cells outside the viewport, such as those the Mac Catalyst focus system realizes off screen.
				await AssertEventually(() => onlyHeaderVisible != nativeView.VisibleCells.Any(cell => cell.Frame.IntersectsWith(nativeView.Bounds)),
					message: "The header should hide the items once it is laid out at its measured size.");

				using var cachedCell = new UICollectionViewCell(new CGRect(0, 2000, 300, 40));
				using var cachedIndexPath = NSIndexPath.FromItemSection(0, 0);

				ScrollAndSample(500);
				ItemsViewScrolledEventArgs scrolled = null;
				collectionView.Scrolled += (_, e) => scrolled = e;
				ScrollAndSample(600);

				Assert.NotNull(scrolled);
				Assert.Equal(onlyHeaderVisible ? 0 : 600 + (double)nativeView.ContentInset.Top, scrolled.VerticalOffset, 3);
				Assert.Equal(onlyHeaderVisible ? 0 : 100, scrolled.VerticalDelta, 3);
				if (onlyHeaderVisible)
				{
					Assert.Equal(-1, scrolled.FirstVisibleItemIndex);
					Assert.Equal(-1, scrolled.CenterItemIndex);
					Assert.Equal(-1, scrolled.LastVisibleItemIndex);
				}

				void ScrollAndSample(int offset)
				{
					if (!onlyHeaderVisible)
					{
						nativeView.SetContentOffset(new CGPoint(0, offset), false);
						return;
					}

					// Sample exactly once after providing the cache state, without relying on the host's focus behavior.
					var cacheView = Assert.IsType<CollectionViewWithCachedCell>(nativeView);
					cacheView.Delegate = null;
					try
					{
						cacheView.SetContentOffset(new CGPoint(0, offset), false);
						Assert.Equal(offset, (double)cacheView.ContentOffset.Y, 3);

						cacheView.CachedItem = (cachedCell, cachedIndexPath);
						Assert.Contains(cachedIndexPath, cacheView.IndexPathsForVisibleItems);
						var reportedCells = cacheView.VisibleCells;
						Assert.Contains(cachedCell, reportedCells);
						Assert.DoesNotContain(reportedCells, cell => cell.Frame.IntersectsWith(cacheView.Bounds));
						delegator.Scrolled(cacheView);
					}
					finally
					{
						cacheView.CachedItem = null;
						cacheView.Delegate = delegator;
					}
				}
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task ScrolledOnlyLooksUpCachedCellPathsWhenCenterHitTestMisses(bool centerHitsItem)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CachedCellCollectionViewHandler>();
			}));

			var collectionView = new CollectionView
			{
				HeightRequest = 400,
				WidthRequest = 300,
				IsGrouped = true,
				ItemsSource = new[] { Enumerable.Range(0, 8).ToArray(), Enumerable.Range(8, 20).ToArray() },
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40, Text = "Item" }),
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = Assert.IsType<CollectionViewWithCachedCell>(handler.Controller.CollectionView);
				using var first = NSIndexPath.FromItemSection(4, 0);
				using var fallback = NSIndexPath.FromItemSection(0, 1);
				using var center = NSIndexPath.FromItemSection(2, 1);
				await AssertEventually(() => native.NumberOfSections() == 2 && native.CellForItem(first) is not null, timeout: 5000);
				var frame = native.CollectionViewLayout.LayoutAttributesForItem(first).Frame;
				native.SetContentOffset(new CGPoint(native.ContentOffset.X, frame.Y + frame.Height / 2), false);
				await AssertEventually(() => native.CellForItem(fallback) is { } cell && cell.Frame.IntersectsWith(native.Bounds), timeout: 5000);
				native.FindItemAtPoint = _ => centerHitsItem ? center : null;
				ItemsViewScrolledEventArgs scrolled = null;
				EventHandler<ItemsViewScrolledEventArgs> observe = (_, e) => scrolled = e;
				collectionView.Scrolled += observe;
				try
				{
					var previousLookups = native.CellPathLookups;
					native.Delegate.Scrolled(native);

					Assert.NotNull(scrolled);
					Assert.Equal(centerHitsItem ? 10 : 8, scrolled.CenterItemIndex);
					if (centerHitsItem)
						Assert.Equal(previousLookups, native.CellPathLookups);
					else
					{
						Assert.NotEqual(scrolled.FirstVisibleItemIndex, scrolled.CenterItemIndex);
						Assert.True(native.CellPathLookups > previousLookups);
					}
				}
				finally
				{
					collectionView.Scrolled -= observe;
					native.FindItemAtPoint = null;
				}
			});
		}

		class CachedCellCollectionViewHandler : CollectionViewHandler2
		{
			public CachedCellCollectionViewHandler()
			{
			}

			protected override ItemsViewController2<ReorderableItemsView> CreateController(ReorderableItemsView itemsView, UICollectionViewLayout layout) =>
				new CachedCellCollectionViewController(itemsView, layout);
		}

		class CachedCellCollectionViewController(ReorderableItemsView itemsView, UICollectionViewLayout layout)
			: ReorderableItemsViewController2<ReorderableItemsView>(itemsView, layout)
		{
			public override void LoadView() => CollectionView = new CollectionViewWithCachedCell(ItemsViewLayout);
		}

		class CollectionViewWithCachedCell(UICollectionViewLayout layout) : MauiCollectionView(CGRect.Empty, layout)
		{
			public (UICollectionViewCell Cell, NSIndexPath IndexPath)? CachedItem { get; set; }
			public Func<CGPoint, NSIndexPath> FindItemAtPoint { get; set; }
			public int CellPathLookups { get; private set; }

			public override UICollectionViewCell[] VisibleCells => CachedItem is { } item ? [.. base.VisibleCells, item.Cell] : base.VisibleCells;

			public override NSIndexPath[] IndexPathsForVisibleItems => CachedItem is { } item ? [.. base.IndexPathsForVisibleItems, item.IndexPath] : base.IndexPathsForVisibleItems;

			public override NSIndexPath IndexPathForCell(UICollectionViewCell cell)
			{
				CellPathLookups++;
				return CachedItem is { } item && cell == item.Cell ? item.IndexPath : base.IndexPathForCell(cell);
			}

			public override NSIndexPath IndexPathForItemAtPoint(CGPoint point) =>
				FindItemAtPoint is { } findItem ? findItem(point) : base.IndexPathForItemAtPoint(point);
		}

		class VisibleItemsCountingDelegator : ReorderableItemsViewDelegator2<ReorderableItemsView, ReorderableItemsViewController2<ReorderableItemsView>>
		{
			public VisibleItemsCountingDelegator(UICollectionViewLayout layout, ItemsViewController2<ReorderableItemsView> controller)
				: base(layout, Assert.IsType<ReorderableItemsViewController2<ReorderableItemsView>>(controller))
			{
			}

			public int VisibleItemsLookups { get; private set; }

			protected override (bool VisibleItems, int First, int Center, int Last) GetVisibleItemsIndex()
			{
				VisibleItemsLookups++;
				return base.GetVisibleItemsIndex();
			}
		}

		class CollectionViewOverridingOnScrolled : CollectionView
		{
			protected override void OnScrolled(ItemsViewScrolledEventArgs e) => base.OnScrolled(e);
		}

		class VisibleIndexPathsCountingDelegator : ItemsViewDelegator2<ReorderableItemsView, ItemsViewController2<ReorderableItemsView>>
		{
			public VisibleIndexPathsCountingDelegator(UICollectionViewLayout layout, ItemsViewController2<ReorderableItemsView> controller)
				: base(layout, controller)
			{
			}

			public int VisibleItemsLookups { get; private set; }

			protected override (bool VisibleItems, NSIndexPath First, NSIndexPath Center, NSIndexPath Last) GetVisibleItemsIndexPath()
			{
				VisibleItemsLookups++;
				return base.GetVisibleItemsIndexPath();
			}
		}

#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
		class LegacyVisibleItemsCountingDelegator : ItemsViewDelegator<CollectionView, StructuredItemsViewController<CollectionView>>
		{
			public LegacyVisibleItemsCountingDelegator(ItemsViewLayout layout, StructuredItemsViewController<CollectionView> controller)
				: base(layout, controller)
			{
			}

			public int VisibleItemsLookups { get; private set; }
			public int VisibleIndexPathLookups { get; private set; }

			protected override (bool VisibleItems, int First, int Center, int Last) GetVisibleItemsIndex()
			{
				VisibleItemsLookups++;
				return base.GetVisibleItemsIndex();
			}

			protected override (bool VisibleItems, NSIndexPath First, NSIndexPath Center, NSIndexPath Last) GetVisibleItemsIndexPath()
			{
				VisibleIndexPathLookups++;
				return (false, null, null, null);
			}
		}
#pragma warning restore CS0618

		[Theory]
		[InlineData(false, true, 0, 0)]
		[InlineData(true, true, 0, 0)]
		[InlineData(false, false, 0, 0)]
		[InlineData(false, true, 1, 6)]
		[InlineData(false, true, 4, 0)]
		[InlineData(true, true, 4, 6)]
		[InlineData(false, false, 4, 6)]
		public async Task HorizontalCollectionViewPreMountHeightMeasuresContent(
			bool isGrouped, bool hasTemplate, int span, double verticalSpacing)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var items = new ObservableCollection<string> { "Item" };
				ItemsLayout itemsLayout = span == 0
					? new LinearItemsLayout(ItemsLayoutOrientation.Horizontal)
					: new GridItemsLayout(span, ItemsLayoutOrientation.Horizontal) { VerticalItemSpacing = verticalSpacing };
				var collectionView = new CollectionView
				{
					ItemsLayout = itemsLayout,
					IsGrouped = isGrouped,
					ItemsSource = isGrouped
						? new ObservableCollection<ObservableCollection<string>> { new(), items }
						: items,
					ItemTemplate = hasTemplate ? new DataTemplate(() =>
					{
						var label = new Label { FontSize = 20 };
						label.SetBinding(Label.TextProperty, ".");
						return label;
					}) : null
				};
				var expectedLabel = new Label { Text = "Item", FontSize = 20 };
				expectedLabel.ToPlatform(MauiContext);
				using var defaultLabel = new UILabel { Text = "Item", Font = UIFont.PreferredBody };
				var expectedHeight = hasTemplate
					? ((IView)expectedLabel).Measure(double.PositiveInfinity, double.PositiveInfinity).Height
					: defaultLabel.IntrinsicContentSize.Height;
				Assert.True(expectedHeight > 0);
				if (span > 0)
				{
					expectedHeight = expectedHeight * span + verticalSpacing * (span - 1);
				}

				var handler = new CollectionViewHandler2();
				handler.SetMauiContext(MauiContext);
				collectionView.Handler = handler;
				try
				{
					var platformView = handler.Controller.CollectionView;
					Assert.Null(platformView.Window);
					var originalFrame = platformView.Frame;

					for (int i = 0; i < 2; i++)
					{
						var desiredSize = handler.GetDesiredSize(350, double.PositiveInfinity);
						Assert.Equal(expectedHeight, desiredSize.Height, 1);
						Assert.Equal(originalFrame, platformView.Frame);
					}
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
					expectedLabel.DisconnectHandlers();
				}
			});
		}

		[Fact]
		public async Task HorizontalGridInAutoRowDisplaysItems()
		{
			SetupBuilder();

			const int span = 4;
			const double itemHeight = 32;
			const double verticalSpacing = 5;
			var items = new[] { "Item 1", "Item 2", "Item 3", "Item 4" };
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				ItemsLayout = new GridItemsLayout(span, ItemsLayoutOrientation.Horizontal)
				{
					VerticalItemSpacing = verticalSpacing
				},
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label { HeightRequest = itemHeight, WidthRequest = 80 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};
			var layout = new Grid
			{
				RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }
			};
			layout.Add(collectionView);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var handler = Assert.IsType<CollectionViewHandler2>(collectionView.Handler);
				var platformView = handler.Controller.CollectionView;
				var expectedHeight = itemHeight * span + verticalSpacing * (span - 1);

				await AssertEventually(() => platformView.VisibleCells.Length == items.Length &&
					Math.Abs(collectionView.Height - expectedHeight) <= 1,
					message: "The four-row CollectionView should display its items in the Auto row.");

				double previousBottom = 0;
				for (int i = 0; i < items.Length; i++)
				{
					using var indexPath = NSIndexPath.Create(0, i);
					var cell = Assert.IsAssignableFrom<TemplatedCell2>(platformView.CellForItem(indexPath));
					var label = Assert.IsType<Label>(cell.PlatformHandler.VirtualView);
					Assert.Equal(items[i], label.Text);
					Assert.True((double)cell.Frame.Height >= itemHeight - 1);
					if (i > 0)
					{
						Assert.True((double)cell.Frame.Top >= previousBottom + verticalSpacing - 1);
					}
					previousBottom = (double)cell.Frame.Bottom;
					Assert.True(previousBottom <= (double)platformView.Bounds.Height + 1);
				}
			});
		}

		[Fact]
		public async Task HorizontalGridWithEmptyGroupsDoesNotMeasureItemSpacing()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = new ObservableCollection<ObservableCollection<string>> { new() },
					ItemsLayout = new GridItemsLayout(4, ItemsLayoutOrientation.Horizontal) { VerticalItemSpacing = 6 }
				};
				var handler = new CollectionViewHandler2();
				handler.SetMauiContext(MauiContext);
				collectionView.Handler = handler;
				try
				{
					Assert.Equal(0, handler.GetDesiredSize(350, double.PositiveInfinity).Height, 1);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(0, false, double.PositiveInfinity, 250, -1, double.PositiveInfinity)]
		[InlineData(1, false, double.PositiveInfinity, 250, -1, double.PositiveInfinity)]
		[InlineData(3, false, double.PositiveInfinity, 250, -1, double.PositiveInfinity)]
		[InlineData(3, true, double.PositiveInfinity, 250, -1, double.PositiveInfinity)]
		[InlineData(3, false, 400, 400, -1, double.PositiveInfinity)]
		[InlineData(3, false, double.PositiveInfinity, 300, 300, double.PositiveInfinity)]
		[InlineData(3, false, double.PositiveInfinity, 300, -1, 300)]
		public async Task HorizontalCollectionViewPreMountHeightRespectsConstraints(
			int itemCount, bool isGrouped, double heightConstraint, double expectedHeight, double heightRequest, double maximumHeight)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var items = new ObservableCollection<string>();
				for (int i = 0; i < itemCount; i++)
				{
					items.Add($"Project {i}");
				}

				var collectionView = new CollectionView
				{
					MinimumHeightRequest = 250,
					HeightRequest = heightRequest,
					MaximumHeightRequest = maximumHeight,
					ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal),
					IsGrouped = isGrouped,
					ItemsSource = isGrouped
						? new ObservableCollection<ObservableCollection<string>> { items }
						: items,
					ItemTemplate = new DataTemplate(() => new Label { Text = "Project", WidthRequest = 200 })
				};

				// The test helper measures and arranges the view; this test needs an unmeasured handler.
				var handler = new CollectionViewHandler2();
				handler.SetMauiContext(MauiContext);
				collectionView.Handler = handler;
				try
				{
					var platformView = handler.Controller.CollectionView;
					Assert.Null(platformView.Window);
					Assert.Equal(0, platformView.CollectionViewLayout.CollectionViewContentSize.Width);
					var originalFrame = platformView.Frame;

					for (int i = 0; i < 2; i++)
					{
						var desiredSize = handler.GetDesiredSize(350, heightConstraint);
						Assert.Equal(expectedHeight, desiredSize.Height, 1);
						Assert.Equal(originalFrame, platformView.Frame);
					}
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(double.PositiveInfinity, 250)]
		[InlineData(320, 320)]
		public async Task VerticalCollectionViewPreMountWidthRespectsConstraints(double widthConstraint, double expectedWidth)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView
				{
					MinimumWidthRequest = 250,
					HeightRequest = 300,
					ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
					ItemsSource = new[] { "Row 1", "Row 2", "Row 3", "Row 4", "Row 5", "Row 6", "Row 7", "Row 8" },
					ItemTemplate = new DataTemplate(() => new Label { Text = "Row", HeightRequest = 40 })
				};

				var handler = new CollectionViewHandler2();
				handler.SetMauiContext(MauiContext);
				collectionView.Handler = handler;
				try
				{
					var platformView = handler.Controller.CollectionView;
					Assert.Null(platformView.Window);
					var originalFrame = platformView.Frame;

					for (int i = 0; i < 2; i++)
					{
						var desiredSize = handler.GetDesiredSize(widthConstraint, 300);
						if (double.IsPositiveInfinity(widthConstraint))
						{
							Assert.Equal(expectedWidth, desiredSize.Width, 1);
						}
						else
						{
							Assert.InRange(desiredSize.Width, collectionView.MinimumWidthRequest, expectedWidth);
						}
						Assert.Equal(300, desiredSize.Height, 1);
						Assert.Equal(originalFrame, platformView.Frame);
					}
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(350, 400, -1, double.PositiveInfinity)]
		[InlineData(350, double.PositiveInfinity, -1, double.PositiveInfinity)]
		[InlineData(double.PositiveInfinity, 400, 250, double.PositiveInfinity)]
		[InlineData(double.PositiveInfinity, 400, -1, 250)]
		[InlineData(350, 400, -1, 250)]
		[InlineData(double.PositiveInfinity, 400, 300, 250)]
		public async Task VerticalCollectionViewPreMountHeightMeasuresContent(
			double widthConstraint, double heightConstraint, double widthRequest, double maximumWidth)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView
				{
					WidthRequest = widthRequest,
					MaximumWidthRequest = maximumWidth,
					ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
					ItemsSource = new[] { "Task 1", "Task 2", "Task 3" },
					ItemTemplate = new DataTemplate(() => new Label { Text = "Task", HeightRequest = 50 })
				};

				var handler = new CollectionViewHandler2();
				handler.SetMauiContext(MauiContext);
				collectionView.Handler = handler;
				try
				{
					var platformView = handler.Controller.CollectionView;
					Assert.Null(platformView.Window);
					var originalFrame = platformView.Frame;

					var desiredSize = handler.GetDesiredSize(widthConstraint, heightConstraint);
					Assert.Equal(150, desiredSize.Height, 1);
					Assert.Equal(originalFrame, platformView.Frame);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task EmptyViewTemplateRespectsRequestedSize(bool replaceCustomEmptyView, bool hasHeaderAndFooter)
		{
			SetupBuilder();

			Grid templateContent = null;
			var template = new DataTemplate(() =>
			{
				templateContent = new Grid
				{
					WidthRequest = 240,
					HeightRequest = 120,
					HorizontalOptions = LayoutOptions.Center,
					VerticalOptions = LayoutOptions.Center,
					Children = { new Label { Text = "No items" } }
				};
				return templateContent;
			});

			var customEmptyView = new Grid
			{
				WidthRequest = 180,
				HeightRequest = 80,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center
			};
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 400,
				ItemsSource = Array.Empty<string>(),
				EmptyView = replaceCustomEmptyView ? customEmptyView : null,
				EmptyViewTemplate = replaceCustomEmptyView ? null : template,
				Header = hasHeaderAndFooter ? new Label { Text = "Header", HeightRequest = 50 } : null,
				Footer = hasHeaderAndFooter ? new Label { Text = "Footer", HeightRequest = 30 } : null
			};
			var initialFrame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await WaitForUIUpdate(initialFrame, collectionView);
				var nativeCollectionView = handler.Controller.CollectionView;

				if (replaceCustomEmptyView)
				{
					await AssertEventually(() => customEmptyView.Handler?.PlatformView is UIView view &&
						view.Bounds.Width > 0 && view.Bounds.Height > 0);

					collectionView.EmptyView = null;
					collectionView.EmptyViewTemplate = template;
				}

				await AssertEventually(() => templateContent?.Handler?.PlatformView is UIView view &&
					view.Bounds.Width > 0 && view.Bounds.Height > 0);

				if (hasHeaderAndFooter)
				{
					await AssertEventually(() =>
						nativeCollectionView.ViewWithTag(StructuredItemsViewController2<ReorderableItemsView>.HeaderTag)?.Frame.Height > 0 &&
						nativeCollectionView.ViewWithTag(StructuredItemsViewController2<ReorderableItemsView>.FooterTag)?.Frame.Height > 0);
				}

				nativeCollectionView.SetNeedsLayout();
				nativeCollectionView.LayoutIfNeeded();

				var originalFrame = nativeCollectionView.Frame;
				try
				{
					nativeCollectionView.Frame = new CGRect(40, 60, 300, 400);
					handler.Controller.LayoutEmptyView();

					var nativeContent = Assert.IsAssignableFrom<UIView>(templateContent.Handler.PlatformView);
					Assert.Equal(240, nativeContent.Bounds.Width, 1);
					Assert.Equal(120, nativeContent.Bounds.Height, 1);

					var headerHeight = hasHeaderAndFooter
						? nativeCollectionView.ViewWithTag(StructuredItemsViewController2<ReorderableItemsView>.HeaderTag).Frame.Height
						: 0;
					var footerHeight = hasHeaderAndFooter
						? nativeCollectionView.ViewWithTag(StructuredItemsViewController2<ReorderableItemsView>.FooterTag).Frame.Height
						: 0;
					Assert.Equal(nativeCollectionView.Bounds.X + nativeCollectionView.Bounds.Width / 2,
						nativeContent.Center.X, 1);
					Assert.Equal(headerHeight +
						(nativeCollectionView.Bounds.Height - headerHeight - footerHeight) / 2,
						nativeContent.Center.Y, 1);
				}
				finally
				{
					nativeCollectionView.Frame = originalFrame;
					handler.Controller.LayoutEmptyView();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task EmptyViewTemplateUsesCollectionCoordinatesInOffsetRtlView(bool alignStart)
		{
			SetupBuilder();

			var templateContent = new Grid();
			if (alignStart)
			{
				templateContent.WidthRequest = 120;
				templateContent.HorizontalOptions = LayoutOptions.Start;
			}

			var collectionView = new CollectionView
			{
				FlowDirection = FlowDirection.RightToLeft,
				WidthRequest = 300,
				HeightRequest = 400,
				ItemsSource = Array.Empty<string>(),
				EmptyViewTemplate = new DataTemplate(() => templateContent)
			};
			var initialFrame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await WaitForUIUpdate(initialFrame, collectionView);
				await AssertEventually(() => templateContent.Handler?.PlatformView is UIView view &&
					view.Bounds.Width > 0 && view.Bounds.Height > 0);

				var controller = handler.Controller;
				var nativeCollectionView = controller.CollectionView;
				Assert.Equal(UIUserInterfaceLayoutDirection.RightToLeft, nativeCollectionView.EffectiveUserInterfaceLayoutDirection);

				var originalFrame = nativeCollectionView.Frame;
				try
				{
					nativeCollectionView.Frame = new CGRect(40, originalFrame.Y, 300, 400);
					controller.LayoutEmptyView();

					var nativeContent = Assert.IsAssignableFrom<UIView>(templateContent.Handler?.PlatformView);
					var expectedWidth = alignStart ? 120 : 300;
					Assert.Equal(expectedWidth, nativeContent.Bounds.Width, 1);
					Assert.Equal(nativeCollectionView.Bounds.Right - expectedWidth / 2.0, nativeContent.Center.X, 1);
				}
				finally
				{
					nativeCollectionView.Frame = originalFrame;
					controller.LayoutEmptyView();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task EmptyViewTemplatePreservesEmptySlotMeasurement(bool hasHeaderAndFooter)
		{
			SetupBuilder();

			var templateContent = new Grid { WidthRequest = 240, HeightRequest = 120 };
			var collectionView = new CollectionView
			{
				ItemsSource = Array.Empty<string>(),
				EmptyView = new Grid { WidthRequest = 180, HeightRequest = 80 },
				Header = hasHeaderAndFooter ? new Label { Text = "Header", HeightRequest = 50 } : null,
				Footer = hasHeaderAndFooter ? new Label { Text = "Footer", HeightRequest = 30 } : null
			};
			var initialFrame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await WaitForUIUpdate(initialFrame, collectionView);
				var controller = handler.Controller;
				var nativeCollectionView = controller.CollectionView;

				if (hasHeaderAndFooter)
				{
					await AssertEventually(() =>
						nativeCollectionView.ViewWithTag(StructuredItemsViewController2<ReorderableItemsView>.HeaderTag)?.Frame.Height > 0 &&
						nativeCollectionView.ViewWithTag(StructuredItemsViewController2<ReorderableItemsView>.FooterTag)?.Frame.Height > 0);
				}

				var originalFrame = nativeCollectionView.Frame;
				try
				{
					// Supply a viewport without masking GetDesiredSize with a HeightRequest.
					nativeCollectionView.Frame = new CGRect(0, 0, 300, 400);
					var emptySlot = controller.LayoutEmptyView();
					var expectedHeight = hasHeaderAndFooter ? 320 : 400;
					Assert.Equal(expectedHeight, emptySlot.Height, 1);
					var customViewSize = handler.GetDesiredSize(300, double.PositiveInfinity);
					Assert.Equal(expectedHeight, customViewSize.Height, 1);

					collectionView.EmptyView = null;
					collectionView.EmptyViewTemplate = new DataTemplate(() => templateContent);
					controller.LayoutEmptyView();

					var templateSize = handler.GetDesiredSize(300, double.PositiveInfinity);
					Assert.Equal(customViewSize, templateSize);
					var nativeContent = Assert.IsAssignableFrom<UIView>(templateContent.Handler.PlatformView);
					Assert.Equal(240, nativeContent.Bounds.Width, 1);
					Assert.Equal(120, nativeContent.Bounds.Height, 1);
				}
				finally
				{
					nativeCollectionView.Frame = originalFrame;
					controller.LayoutEmptyView();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task EmptyViewTemplateCollapsesAndRestoresWithEmptySlot(bool collapseWidth)
		{
			SetupBuilder();

			var templateContent = new Grid { WidthRequest = 240, HeightRequest = 120 };
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 400,
				ItemsSource = Array.Empty<string>(),
				EmptyViewTemplate = new DataTemplate(() => templateContent),
				Header = new Label { Text = "Header", HeightRequest = 50 },
				Footer = new Label { Text = "Footer", HeightRequest = 30 }
			};
			var initialFrame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await WaitForUIUpdate(initialFrame, collectionView);
				var controller = handler.Controller;
				var nativeCollectionView = controller.CollectionView;
				await AssertEventually(() => templateContent.Handler?.PlatformView is UIView view &&
					view.Bounds.Width > 0 && view.Bounds.Height > 0 &&
					nativeCollectionView.ViewWithTag(StructuredItemsViewController2<ReorderableItemsView>.HeaderTag)?.Frame.Height > 0 &&
					nativeCollectionView.ViewWithTag(StructuredItemsViewController2<ReorderableItemsView>.FooterTag)?.Frame.Height > 0);

				var nativeContent = Assert.IsAssignableFrom<UIView>(templateContent.Handler.PlatformView);
				var originalFrame = nativeCollectionView.Frame;
				try
				{
					controller.LayoutEmptyView();
					Assert.Equal(240, nativeContent.Bounds.Width, 1);
					Assert.Equal(120, nativeContent.Bounds.Height, 1);

					var header = nativeCollectionView.ViewWithTag(StructuredItemsViewController2<ReorderableItemsView>.HeaderTag);
					var footer = nativeCollectionView.ViewWithTag(StructuredItemsViewController2<ReorderableItemsView>.FooterTag);
					nativeCollectionView.Frame = collapseWidth
						? new CGRect(originalFrame.X, originalFrame.Y, 0, originalFrame.Height)
						: new CGRect(originalFrame.X, originalFrame.Y, originalFrame.Width, header.Frame.Height + footer.Frame.Height);
					var emptySlot = controller.LayoutEmptyView();

					Assert.Equal(0, collapseWidth ? nativeContent.Bounds.Width : nativeContent.Bounds.Height);
					Assert.Equal(emptySlot.Size.ToSize(), controller.GetSize());

					nativeCollectionView.Frame = originalFrame;
					var restoredSlot = controller.LayoutEmptyView();
					Assert.Equal(240, nativeContent.Bounds.Width, 1);
					Assert.Equal(120, nativeContent.Bounds.Height, 1);
					Assert.Equal(restoredSlot.Size.ToSize(), controller.GetSize());
				}
				finally
				{
					nativeCollectionView.Frame = originalFrame;
					controller.LayoutEmptyView();
				}
			});
		}

		[Fact(DisplayName = "Grouped CollectionView EmptyView Tracks Groups")]
		public Task GroupedCollectionViewEmptyViewTracksGroups()
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			return VerifyGroupedCollectionViewEmptyViewTracksGroups<CollectionViewHandler>();
#pragma warning restore CS0618
		}

		[Fact(DisplayName = "CollectionViewHandler2 Grouped EmptyView Tracks Groups")]
		public Task GroupedCollectionViewEmptyViewTracksGroups2()
		{
			return VerifyGroupedCollectionViewEmptyViewTracksGroups<CollectionViewHandler2>();
		}

		async Task VerifyGroupedCollectionViewEmptyViewTracksGroups<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>()
			where THandler : class, IElementHandler
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, THandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var group = new ObservableCollection<string> { "Item 1" };
			var groups = new ObservableCollection<ObservableCollection<string>> { group };
			var emptyView = new Label { Text = "Empty" };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				EmptyView = emptyView
			};
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<THandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);

				var platformView = Assert.IsAssignableFrom<UIView>(handler.PlatformView);
				var nativeCollectionView = platformView as UICollectionView
					?? platformView.Subviews.OfType<UICollectionView>().FirstOrDefault();
				Assert.NotNull(nativeCollectionView);

				var emptyPlatformView = Assert.IsAssignableFrom<UIView>(emptyView.Handler.PlatformView);
				var emptyViewWrapper = Assert.IsAssignableFrom<UIView>(emptyPlatformView.Superview);

				await AssertEventually(() => nativeCollectionView.NumberOfItemsInSection(0) == 1);
				Assert.Null(emptyViewWrapper.Superview);

				group.RemoveAt(0);
				await AssertEventually(() => nativeCollectionView.NumberOfItemsInSection(0) == 0);
				Assert.Null(emptyViewWrapper.Superview);

				groups.RemoveAt(0);
				await AssertEventually(() => emptyViewWrapper.Superview is not null);

				groups.Add(new());
				await AssertEventually(() => emptyViewWrapper.Superview is null);
			});
		}

		[Fact(DisplayName = "Grouped CollectionView EmptyView Tracks Groups When Leading Groups Are Empty")]
		public Task GroupedCollectionViewEmptyViewTracksGroupsWithLeadingEmptyGroups()
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			return VerifyGroupedCollectionViewEmptyViewTracksGroupsWithLeadingEmptyGroups<CollectionViewHandler>();
#pragma warning restore CS0618
		}

		[Fact(DisplayName = "CollectionViewHandler2 Grouped EmptyView Tracks Groups When Leading Groups Are Empty")]
		public Task GroupedCollectionViewEmptyViewTracksGroupsWithLeadingEmptyGroups2()
		{
			return VerifyGroupedCollectionViewEmptyViewTracksGroupsWithLeadingEmptyGroups<CollectionViewHandler2>();
		}

		async Task VerifyGroupedCollectionViewEmptyViewTracksGroupsWithLeadingEmptyGroups<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>()
			where THandler : class, IElementHandler
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, THandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var lastGroup = new ObservableCollection<string>();
			var groups = new ObservableCollection<ObservableCollection<string>> { new(), new(), lastGroup };
			var emptyView = new Label { Text = "Empty" };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				EmptyView = emptyView,
				ItemTemplate = new DataTemplate(() => new Label())
			};
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<THandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);

				var platformView = Assert.IsAssignableFrom<UIView>(handler.PlatformView);
				var nativeCollectionView = platformView as UICollectionView
					?? platformView.Subviews.OfType<UICollectionView>().FirstOrDefault();
				Assert.NotNull(nativeCollectionView);

				bool EmptyViewShown() => emptyView.Handler?.PlatformView is UIView view && view.Superview?.Superview is not null;

				// Groups without items are not empty: EmptyView follows the number of groups.
				await AssertEventually(() => nativeCollectionView.NumberOfSections() == 3);
				Assert.False(EmptyViewShown());

				// The first item appears behind leading empty groups.
				lastGroup.Add("Item");
				await AssertEventually(() => nativeCollectionView.NumberOfItemsInSection(2) == 1);
				Assert.False(EmptyViewShown());

				lastGroup.Clear();
				await AssertEventually(() => nativeCollectionView.NumberOfItemsInSection(2) == 0);
				Assert.False(EmptyViewShown());

				groups.Clear();
				await AssertEventually(() => EmptyViewShown());

				groups.Add(new());
				groups.Add(new() { "Item" });
				await AssertEventually(() => !EmptyViewShown() && nativeCollectionView.NumberOfSections() == 2);
				Assert.Equal(1, (int)nativeCollectionView.NumberOfItemsInSection(1));
			});
		}

		[Theory(DisplayName = "Grouped CollectionView Reload Does Not Count Every Group Per Section")]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public Task GroupedCollectionViewReloadDoesNotCountEveryGroupPerSection(bool emptyGroups, bool itemTapped)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			return VerifyGroupedCollectionViewReloadDoesNotCountEveryGroupPerSection<CollectionViewHandler>(emptyGroups, itemTapped);
#pragma warning restore CS0618
		}

		[Theory(DisplayName = "CollectionViewHandler2 Grouped Reload Does Not Count Every Group Per Section")]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public Task GroupedCollectionViewReloadDoesNotCountEveryGroupPerSection2(bool emptyGroups, bool itemTapped)
		{
			return VerifyGroupedCollectionViewReloadDoesNotCountEveryGroupPerSection<CollectionViewHandler2>(emptyGroups, itemTapped);
		}

		async Task VerifyGroupedCollectionViewReloadDoesNotCountEveryGroupPerSection<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>(bool emptyGroups, bool itemTapped)
			where THandler : class, IElementHandler
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, THandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			const int groupCount = 100;
			// Counts enumerations of IEnumerable groups, or Count reads of IList groups. When taps are tracked,
			// IEnumerable groups are read once into snapshots, so the list groups show the repeated counting.
			var reads = new StrongBox<int>();
			var groups = new List<IEnumerable>();
			for (var i = 0; i < groupCount; i++)
			{
				var items = emptyGroups ? Array.Empty<string>() : new[] { $"Item {i}" };
				groups.Add(itemTapped ? new CountingListGroup(reads, items) : new CountingGroup(reads, items));
			}

			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				ItemTemplate = new DataTemplate(() => new Label()),
				HeightRequest = 200
			};
			if (itemTapped)
			{
				// Reading groups has side effects when taps are tracked, so the empty check counts every item.
				collectionView.ItemTapped += (_, _) => { };
			}
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<THandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);

				var platformView = Assert.IsAssignableFrom<UIView>(handler.PlatformView);
				var nativeCollectionView = platformView as UICollectionView
					?? platformView.Subviews.OfType<UICollectionView>().FirstOrDefault();
				Assert.NotNull(nativeCollectionView);
				await AssertEventually(() => nativeCollectionView.NumberOfSections() == groupCount);

				reads.Value = 0;
				nativeCollectionView.ReloadData();
				Assert.Equal(groupCount, (int)nativeCollectionView.NumberOfSections());
				nativeCollectionView.LayoutIfNeeded();

				// UIKit asks for the item count of every section on reload. Before, each of those
				// calls also checked every group for items (up to groupCount * groupCount reads).
				Assert.InRange(reads.Value, groupCount, groupCount * 10);
			});
		}

		sealed class CountingListGroup : ArrayList
		{
			readonly StrongBox<int> _reads;

			public CountingListGroup(StrongBox<int> reads, string[] items) : base(items) => _reads = reads;

			public override int Count
			{
				get
				{
					_reads.Value++;
					return base.Count;
				}
			}
		}

		sealed class CountingGroup : IEnumerable
		{
			readonly StrongBox<int> _enumerations;
			readonly string[] _items;

			public CountingGroup(StrongBox<int> enumerations, params string[] items)
			{
				_enumerations = enumerations;
				_items = items;
			}

			public IEnumerator GetEnumerator()
			{
				_enumerations.Value++;
				return _items.GetEnumerator();
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task GroupedSourceHasNoItemsMatchesItemCount(bool materializeDeferredGroups)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var cases = new List<IEnumerable[]>
				{
					Array.Empty<IEnumerable>(),
					new IEnumerable[] { new List<string>() },
					new IEnumerable[] { new List<string>(), Enumerable.Empty<string>() },
					new IEnumerable[] { new List<string>(), Enumerable.Empty<string>(), Enumerable.Repeat("Item", 1) },
					new IEnumerable[] { new List<string>(), new ObservableCollection<string> { "Item" } },
					new IEnumerable[] { new List<string> { "Item" }, new List<string>() },
					new IEnumerable[] { new List<string>(), "Text" },
				};

				foreach (var groups in cases)
				{
					using var controller = new UICollectionViewController(new UICollectionViewFlowLayout());
					controller.CollectionView.Hidden = true;
					using var source = new ObservableGroupedSource(groups, controller, materializeDeferredGroups);

					Assert.Equal(source.ItemCount == 0, source.HasNoItems());
					Assert.Equal(source.ItemCount == 0, ((IItemsViewSource)source).HasNoItems());
				}
			});
		}

		[Theory]
		[InlineData("View")]
		[InlineData("Template")]
		[InlineData("String")]
		public async Task FooterFollowsEmptyViewUntilThereAreItems(string footer)
		{
			SetupBuilder();

			var items = new ObservableCollection<string>();
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				EmptyView = new Label { Text = "Empty" },
			};

			switch (footer)
			{
				case "View":
					collectionView.Footer = new Label { Text = "Footer" };
					break;
				case "Template":
					collectionView.FooterTemplate = new DataTemplate(() => new Label { Text = "Footer" });
					break;
				default:
					collectionView.Footer = "Footer";
					break;
			}

			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);

				var platformView = Assert.IsAssignableFrom<UIView>(handler.PlatformView);
				var nativeCollectionView = platformView as UICollectionView
					?? platformView.Subviews.OfType<UICollectionView>().First();

				UIView FooterView() => nativeCollectionView.ViewWithTag(StructuredItemsViewController2<ReorderableItemsView>.FooterTag);
				UIView EmptyView() => nativeCollectionView.ViewWithTag(ItemsViewController2<ReorderableItemsView>.EmptyTag);

				// The footer is created in a layout pass and positioned in the next one.
				void Layout()
				{
					nativeCollectionView.SetNeedsLayout();
					nativeCollectionView.LayoutIfNeeded();
				}

				await AssertEventually(() =>
				{
					Layout();
					return FooterView() is { } footerView && EmptyView() is { } emptyView
						&& Math.Abs(footerView.Frame.Top - emptyView.Frame.Bottom) < 0.5;
				});

				items.Add("Item");
				await AssertEventually(() =>
				{
					Layout();
					return EmptyView() is null && FooterView() is { } footerView
						&& Math.Abs(footerView.Frame.Bottom - nativeCollectionView.ContentSize.Height) < 0.5;
				});
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ItemsSourceGroupedClearDoestCrash(bool clearItems)
		{
			SetupBuilder();

			var data = new List<string> { "test 1", "test 2", "test 3" };
			var groupData = new ObservableCollection<CollectionViewStringGroup>
				{
					new ("Header 1", data),
					new ("Header 2", data),
					new ("Header 3", data)
				};

			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 300,
				IsGrouped = true,
				ItemsSource = groupData,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView,
				ItemTemplate = new DataTemplate(() => new Label())
			};
			var initialFrame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await WaitForUIUpdate(initialFrame, collectionView);

				var nativeCollectionView = handler.Controller.CollectionView;
				nativeCollectionView.SetNeedsLayout();
				nativeCollectionView.LayoutIfNeeded();
				Assert.Equal(groupData.Count, (int)nativeCollectionView.NumberOfSections());
				for (int section = 0; section < groupData.Count; section++)
				{
					Assert.Equal(data.Count, (int)nativeCollectionView.NumberOfItemsInSection(section));
				}

				if (clearItems)
				{
					foreach (var group in groupData)
					{
						group.Clear();
					}
				}

				groupData.Clear();
				nativeCollectionView.LayoutIfNeeded();
				Assert.Equal(0, (int)nativeCollectionView.NumberOfSections());

				groupData.Add(new("Header 1", new string[] { "oi" }));
				nativeCollectionView.LayoutIfNeeded();
				Assert.Equal(1, (int)nativeCollectionView.NumberOfSections());
				Assert.Equal(1, (int)nativeCollectionView.NumberOfItemsInSection(0));
			});
		}

		[Fact(DisplayName = "Non-grouped GridItemsLayout with GroupHeaderTemplate uses CollectionView Header and Footer")]
		public async Task NonGroupedGridLayoutWithGroupHeaderTemplateUsesHeaderAndFooter()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 300,
				IsGrouped = false,
				ItemsSource = null,
				GroupHeaderTemplate = new DataTemplate(() => new Label { Text = "Group Header" }),
				Header = new Label { Text = "Header" },
				Footer = new Label { Text = "Footer" },
				ItemTemplate = new DataTemplate(() => new Label())
			};
			var initialFrame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await WaitForUIUpdate(initialFrame, collectionView);

				collectionView.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);

				var nativeCollectionView = handler.Controller.CollectionView;
				nativeCollectionView.SetNeedsLayout();
				nativeCollectionView.LayoutIfNeeded();

				Assert.Equal(1, (int)nativeCollectionView.NumberOfSections());
				Assert.Contains(nativeCollectionView.GetVisibleSupplementaryViews(UICollectionElementKindSectionKey.Header),
					view => view.Tag == StructuredItemsViewController2<ReorderableItemsView>.HeaderTag);
				Assert.Contains(nativeCollectionView.GetVisibleSupplementaryViews(UICollectionElementKindSectionKey.Footer),
					view => view.Tag == StructuredItemsViewController2<ReorderableItemsView>.FooterTag);
			});
		}

		[Theory(DisplayName = "Disabling grouping on a scrolled grid with group headers and no Header or Footer does not crash")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DisablingGroupingOnScrolledGridWithoutHeaderOrFooterDoesNotCrash(bool forceOutgoingLayout)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					RegisterCommonHandlers(handlers);
					handlers.AddHandler<CollectionView, GroupingTransitionCollectionViewHandler>();
				});
			});

			var groupData = new ObservableCollection<CollectionViewStringGroup>();
			for (int i = 0; i < 10; i++)
			{
				groupData.Add(new($"Group {i}", Enumerable.Range(0, 6).Select(n => $"Item {i}-{n}").ToList()));
			}

			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 300,
				IsGrouped = true,
				ItemsSource = groupData,
				ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical),
				GroupHeaderTemplate = new DataTemplate(() => new Label { Text = "Group Header" }),
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40 })
			};
			var initialFrame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<GroupingTransitionCollectionViewHandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(initialFrame, collectionView);

				var controller = Assert.IsType<GroupingTransitionController>(handler.Controller);
				var nativeCollectionView = handler.Controller.CollectionView;
				nativeCollectionView.LayoutIfNeeded();
				nativeCollectionView.SetContentOffset(new CGPoint(0, 200), false);
				nativeCollectionView.LayoutIfNeeded();
				Assert.True(nativeCollectionView.ContentOffset.Y > 0, "The collection must be scrolled before disabling grouping.");
				Assert.NotEmpty(nativeCollectionView.GetVisibleSupplementaryViews(UICollectionElementKindSectionKey.Header));

				controller.OutgoingLayout = nativeCollectionView.CollectionViewLayout;
				controller.ForceLayoutDuringSourceUpdate = forceOutgoingLayout;
				try
				{
					collectionView.IsGrouped = false;
				}
				finally
				{
					controller.OutgoingLayout = null;
					controller.ForceLayoutDuringSourceUpdate = false;
				}

				nativeCollectionView.SetNeedsLayout();
				nativeCollectionView.LayoutIfNeeded();

				Assert.False(controller.ReturnedNullDuringTransition, "A supplementary-view request from the outgoing layout returned null.");
				if (forceOutgoingLayout)
				{
					Assert.True(controller.SupplementaryRequestsDuringTransition > 0,
						"UIKit must request a supplementary view before the layout swap; otherwise the transition concern was not exercised.");
				}
				Assert.Equal(1, (int)nativeCollectionView.NumberOfSections());
				Assert.Equal(groupData.Count, (int)nativeCollectionView.NumberOfItemsInSection(0));
				Assert.Empty(nativeCollectionView.GetVisibleSupplementaryViews(UICollectionElementKindSectionKey.Header));
			});
		}

		public class GroupingTransitionCollectionViewHandler : CollectionViewHandler2
		{
			protected override ItemsViewController2<ReorderableItemsView> CreateController(
				ReorderableItemsView itemsView, UICollectionViewLayout layout) =>
				new GroupingTransitionController(itemsView, layout);
		}

		class GroupingTransitionController : ReorderableItemsViewController2<ReorderableItemsView>
		{
			static readonly NSString MissingSupplementaryViewReuseId = new NSString("GroupingTransitionMissingSupplementaryView");

			public UICollectionViewLayout OutgoingLayout { get; set; }
			public bool ForceLayoutDuringSourceUpdate { get; set; }
			public int SupplementaryRequestsDuringTransition { get; private set; }
			public bool ReturnedNullDuringTransition { get; private set; }

			public GroupingTransitionController(ReorderableItemsView itemsView, UICollectionViewLayout layout)
				: base(itemsView, layout)
			{
			}

			protected override void RegisterViewTypes()
			{
				base.RegisterViewTypes();
				CollectionView.RegisterClassForSupplementaryView(typeof(UICollectionReusableView),
					UICollectionElementKindSection.Header, MissingSupplementaryViewReuseId);
			}

			public override void UpdateItemsSource()
			{
				base.UpdateItemsSource();

				if (ForceLayoutDuringSourceUpdate && OutgoingLayout is not null && !ItemsView.IsGrouped)
				{
					Assert.Equal(OutgoingLayout.Handle, CollectionView.CollectionViewLayout.Handle);
					// Force UIKit's pending layout pass after the source update but before MapIsGrouped swaps layouts.
					CollectionView.SetNeedsLayout();
					CollectionView.LayoutIfNeeded();
				}
			}

			public override UICollectionReusableView GetViewForSupplementaryElement(
				UICollectionView collectionView, NSString elementKind, NSIndexPath indexPath)
			{
				var view = base.GetViewForSupplementaryElement(collectionView, elementKind, indexPath);
				if (OutgoingLayout is not null && !ItemsView.IsGrouped
					&& collectionView.CollectionViewLayout.Handle == OutgoingLayout.Handle
					&& elementKind == UICollectionElementKindSectionKey.Header)
				{
					SupplementaryRequestsDuringTransition++;
					if (view is null)
					{
						ReturnedNullDuringTransition = true;
						// Keep the native runner alive so the test reports the null result as an assertion failure.
						return (UICollectionReusableView)collectionView.DequeueReusableSupplementaryView(
							elementKind, MissingSupplementaryViewReuseId, indexPath);
					}
				}

				return view;
			}
		}

		[Fact(DisplayName = "Removing a grouped CollectionView section does not crash")]
		public async Task RemovingGroupedCollectionViewSectionDoesNotCrash()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var data = new List<string> { "item 1", "item 2" };
			var groupData = new ObservableCollection<CollectionViewStringGroup>
			{
				new("Header 1", data),
				new("Header 2", data),
				new("Header 3", data)
			};

			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 300,
				IsGrouped = true,
				ItemsSource = groupData,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			var initialFrame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await WaitForUIUpdate(initialFrame, collectionView);

				var uiCollectionView = handler.Controller.CollectionView;
				uiCollectionView.SetNeedsLayout();
				uiCollectionView.LayoutIfNeeded();
				Assert.Equal(groupData.Count, (int)uiCollectionView.NumberOfSections());

				groupData.RemoveAt(groupData.Count - 1);

				uiCollectionView.SetNeedsLayout();
				uiCollectionView.LayoutIfNeeded();
				Assert.Equal(groupData.Count, (int)uiCollectionView.NumberOfSections());
			});
		}

		[Fact]
		public async Task HiddenAncestorDoesNotRealizeAllItems()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					handlers.AddHandler<Microsoft.Maui.Controls.ContentView, ContentViewHandler>();
					handlers.AddHandler<Grid, LayoutHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			const int itemCount = 300;
			int created = 0;

			var collectionView = new CollectionView
			{
				HeightRequest = 300,
				VerticalOptions = LayoutOptions.Start,
				ItemTemplate = new DataTemplate(() =>
				{
					created++;
					var label = new Label { Padding = new Thickness(8, 12) };
					label.SetBinding(Label.TextProperty, ".");
					return new Microsoft.Maui.Controls.ContentView { Content = label };
				})
			};
			var panel = new Microsoft.Maui.Controls.ContentView { Content = collectionView };
			var root = new Grid { WidthRequest = 300, HeightRequest = 400 };
			root.Add(panel);

			await CreateHandlerAndAddToWindow<LayoutHandler>(root, async _ =>
			{
				await Task.Delay(500);
				panel.IsVisible = false;
				await Task.Delay(500);

				collectionView.ItemsSource = Enumerable.Range(1, itemCount).Select(i => $"Item {i}").ToList();
				await Task.Delay(1000);
				int createdWhileHidden = created;

				panel.IsVisible = true;
				await Task.Delay(1000);

				Assert.InRange(createdWhileHidden, 0, 50);
				Assert.InRange(created, 1, 50);
			});
		}

		class CollectionViewStringGroup : ObservableCollection<string>
		{
			public string GroupHeader { get; private set; }
			public CollectionViewStringGroup(string header, IEnumerable<string> data) : base(data)
			{
				GroupHeader = header;
			}
		}

		[Fact]
		public async Task CollectionViewItemsArrangeCorrectly()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					handlers.AddHandler<Border, BorderHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var items = Enumerable.Range(1, 50).Select(i => $"Item {i}").ToArray();

			var collectionView = new CollectionView
			{
				ItemsSource = items,
				MaximumHeightRequest = 300,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label
					{
						HorizontalOptions = LayoutOptions.Center,
						VerticalOptions = LayoutOptions.Center,
					};
					label.SetBinding(Label.TextProperty, ".");

					return new Border
					{
						WidthRequest = 200,
						StrokeShape = new RoundRectangle() { CornerRadius = 12 },
						Content = label
					};
				}),
				ItemsLayout = new GridItemsLayout(ItemsLayoutOrientation.Horizontal)
				{
					HorizontalItemSpacing = 50
				}
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				// Get the first cell's content
				var firstCellContent = collectionView.GetVisualTreeDescendants().OfType<Border>().FirstOrDefault();

				Assert.NotNull(firstCellContent);

				var frame = firstCellContent.Frame;

				Assert.True(frame.Width == 200 && frame.Height == 300);

			});
		}

		[Fact]
		public async Task SelectableItemAppliesButtonTraitToNestedAccessibilityElement()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					handlers.AddHandler<Grid, LayoutHandler>();
					handlers.AddHandler<Border, BorderHandler>();
					handlers.AddHandler<Label, LabelHandler>();
					handlers.AddHandler<CheckBox, CheckBoxHandler>();
				});
			});

			Grid taskAccessibilityElement = null;
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Survey Employees" },
				SelectionMode = SelectionMode.Single,
				ItemTemplate = new DataTemplate(() =>
				{
					taskAccessibilityElement = new Grid();
					SemanticProperties.SetDescription(taskAccessibilityElement, "Survey Employees");
					taskAccessibilityElement.Add(new Label { Text = "Survey Employees" });

					var content = new Grid();
					content.Add(taskAccessibilityElement);
					content.Add(new CheckBox());

					return new Border { Content = content };
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertHelpers.AssertEventually(() =>
					taskAccessibilityElement?.Handler?.PlatformView is MauiView platformView &&
					platformView.IsAccessibilityElement &&
					(platformView.AccessibilityTraits & UIAccessibilityTrait.Button) == UIAccessibilityTrait.Button,
					message: "The nested accessibility element was not assigned the Button trait.");

				Assert.NotNull(taskAccessibilityElement);
				Assert.NotNull(taskAccessibilityElement.Handler);
				var platformAccessibilityElement = Assert.IsAssignableFrom<MauiView>(taskAccessibilityElement?.Handler?.PlatformView);

				Assert.True(platformAccessibilityElement.IsAccessibilityElement);
				Assert.Equal(UIAccessibilityTrait.Button,
					platformAccessibilityElement.AccessibilityTraits & UIAccessibilityTrait.Button);
			});
		}

		[Fact]
		public async Task SelectableItemPreservesNativeControlAccessibilityTraits()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					handlers.AddHandler<CheckBox, CheckBoxHandler>();
				});
			});

			CheckBox checkBox = null;
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Survey Employees" },
				SelectionMode = SelectionMode.None,
				ItemTemplate = new DataTemplate(() => checkBox = new CheckBox())
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertHelpers.AssertEventually(() => checkBox?.Handler?.PlatformView is MauiCheckBox,
					message: "The CheckBox item template did not create its native control.");

				var platformCheckBox = Assert.IsAssignableFrom<MauiCheckBox>(checkBox.Handler.PlatformView);
				var originalTraits = platformCheckBox.AccessibilityTraits;

				collectionView.SelectionMode = SelectionMode.Single;

				Assert.Equal(originalTraits, platformCheckBox.AccessibilityTraits);
				Assert.IsAssignableFrom<UIControl>(platformCheckBox);

				collectionView.SelectionMode = SelectionMode.None;

				Assert.Equal(originalTraits, platformCheckBox.AccessibilityTraits);
			});
		}

		[Fact]
		public Task LegacyRebindingTemplatedCellKeepsOneLayoutSubscriptionWithoutAllocating()
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CollectionView, RebindingCollectionViewHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));

			return InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView
				{
					ItemsSource = new[] { "A" },
					ItemTemplate = new DataTemplate(() => new Label { Text = "Item" })
				};

				var handler = CreateHandler<RebindingCollectionViewHandler>(collectionView);
				var controller = Assert.IsType<RebindingItemsViewController>(handler.Controller);
				using var index = NSIndexPath.FromItemSection(0, 0);
				var cell = new VerticalCell(CGRect.Empty);
				try
				{
					// Warm up: the first bind creates the content, later binds reuse it like a recycled cell.
					controller.Rebind(cell, index);
					controller.Rebind(cell, index);

					long before = GC.GetAllocatedBytesForCurrentThread();
					for (int i = 0; i < 100; i++)
					{
						controller.Rebind(cell, index);
					}
					long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

					// Rebinding the same item must not churn the controller's LayoutAttributesChanged
					// subscription (two delegates and a weak reference per bind) or its realized cell list.
					Assert.Equal(0, allocated);

					// The controller is still subscribed exactly once.
					using var attributes = UICollectionViewLayoutAttributes.CreateForCell(index);
					attributes.Frame = new CGRect(0, 0, 100, 40);
					cell.PreferredLayoutAttributesFittingAttributes(attributes);
					Assert.Equal(1, controller.CachedCellAttributes);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
					cell.Dispose();
				}
			});
#pragma warning restore CS0618
		}

#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
		class RebindingCollectionViewHandler : CollectionViewHandler
		{
			protected override ItemsViewController<ReorderableItemsView> CreateController(ReorderableItemsView itemsView, ItemsViewLayout layout)
				=> new RebindingItemsViewController(itemsView, layout);
		}

		class RebindingItemsViewController : ReorderableItemsViewController<ReorderableItemsView>
		{
			public RebindingItemsViewController(ReorderableItemsView itemsView, ItemsViewLayout layout)
				: base(itemsView, layout)
			{
			}

			public int CachedCellAttributes { get; private set; }

			public void Rebind(TemplatedCell cell, NSIndexPath indexPath) => UpdateTemplatedCell(cell, indexPath);

			protected override void CacheCellAttributes(NSIndexPath indexPath, CGSize size)
			{
				CachedCellAttributes++;
				base.CacheCellAttributes(indexPath, size);
			}
		}
#pragma warning restore CS0618

		[Fact]
		public Task LegacyMeasuredItemClearsButtonTraitAfterContentTransfer()
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
				handlers.AddHandler<Grid, LayoutHandler>();
			}));

			return InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView
				{
					ItemsSource = new[] { "A" },
					SelectionMode = SelectionMode.None,
					ItemTemplate = new DataTemplate(() =>
					{
						var grid = new Grid();
						SemanticProperties.SetDescription(grid, "Item");
						return grid;
					})
				};
				void OnItemTapped(object sender, ItemTappedEventArgs args) { }
				collectionView.ItemTapped += OnItemTapped;

				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				try
				{
					using var index = NSIndexPath.FromItemSection(0, 0);
					var measuredCell = Assert.IsAssignableFrom<TemplatedCell>(handler.Controller.CreateMeasurementCell(index));
					var root = Assert.Single(measuredCell.ContentView.Subviews);
					Assert.True(root.IsAccessibilityElement);
					Assert.True((root.AccessibilityTraits & UIAccessibilityTrait.Button) != 0);
					root.AccessibilityTraits |= UIAccessibilityTrait.Header;

					using var displayedCell = new VerticalCell(CGRect.Empty);
					displayedCell.UseContent(measuredCell);
					Assert.Same(root, Assert.Single(displayedCell.ContentView.Subviews));

					collectionView.ItemTapped -= OnItemTapped;
					displayedCell.UpdateAccessibilityTraits(collectionView);
					Assert.False((root.AccessibilityTraits & UIAccessibilityTrait.Button) != 0);
					Assert.True((root.AccessibilityTraits & UIAccessibilityTrait.Header) != 0);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
#pragma warning restore CS0618
		}

		[Fact]
		public async Task ItemTappedEnablesSelectionInputAndButtonTraitInSelectionModeNone()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					handlers.AddHandler<Grid, LayoutHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var items = new List<Grid>();
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "A", "B" },
				SelectionMode = SelectionMode.None,
				ItemTemplate = new DataTemplate(() =>
				{
					// The Button trait goes on the item's accessibility element
					var accessibilityElement = new Grid();
					SemanticProperties.SetDescription(accessibilityElement, "Item");
					accessibilityElement.Add(new Label { Text = "Item" });
					items.Add(accessibilityElement);
					return accessibilityElement;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var uiCollectionView = handler.Controller.CollectionView;

				// The template is also instantiated outside of cells (for example to measure items), so only
				// look at the items shown in the collection view's cells
				UIView[] CellItems() => items
					.Select(l => l.Handler?.PlatformView as UIView)
					.Where(v => v is not null && v.IsDescendantOfView(uiCollectionView))
					.ToArray();
				bool AllHaveButtonTrait(bool expected) =>
					CellItems().All(v => ((v.AccessibilityTraits & UIAccessibilityTrait.Button) != 0) == expected);

				await AssertHelpers.AssertEventually(() => CellItems() is { Length: 2 } cellItems && cellItems.All(v => v.IsAccessibilityElement),
					message: "The items were not realized in cells as accessibility elements.");

				Assert.False(uiCollectionView.AllowsSelection);
				Assert.True(AllHaveButtonTrait(false));

				var taps = new List<ItemTappedEventArgs>();
				void OnItemTapped(object sender, ItemTappedEventArgs e) => taps.Add(e);
				collectionView.ItemTapped += OnItemTapped;

				Assert.True(uiCollectionView.AllowsSelection);
				Assert.True(AllHaveButtonTrait(true), "Items that report taps should have the Button trait.");

				// A tap asks the delegate first; in None mode the tap is reported and the selection refused
				var shouldSelect = ((UICollectionViewDelegate)uiCollectionView.Delegate).ShouldSelectItem(uiCollectionView, NSIndexPath.FromItemSection(1, 0));

				Assert.False(shouldSelect);
				await AssertHelpers.AssertEventually(() => taps.Count == 1, message: "The tap was not reported.");
				Assert.Equal("B", Assert.Single(taps).Item);
				Assert.Empty(uiCollectionView.GetIndexPathsForSelectedItems());

				collectionView.ItemTapped -= OnItemTapped;

				Assert.False(uiCollectionView.AllowsSelection);
				Assert.True(AllHaveButtonTrait(false), "The Button trait should be removed with the last ItemTapped handler.");
			});
		}

		[Fact]
		public Task NativeSelectionCanBeEnabledWithoutItemTapped()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<CollectionView, CollectionViewHandler2>()));

			var collectionView = CreateNativeSelectionCollectionView();
			return CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
				AssertNativeSelectionRequiresNoTapObserver(collectionView, handler.Controller.CollectionView));
		}

		[Fact]
		public Task LegacyNativeSelectionCanBeEnabledWithoutItemTapped()
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<CollectionView, CollectionViewHandler>()));

			var collectionView = CreateNativeSelectionCollectionView();
			return CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
				AssertNativeSelectionRequiresNoTapObserver(collectionView, handler.Controller.CollectionView));
#pragma warning restore CS0618
		}

		static CollectionView CreateNativeSelectionCollectionView() => new()
		{
			ItemsSource = new[] { "A" },
			SelectionMode = SelectionMode.None
		};

		static void AssertNativeSelectionRequiresNoTapObserver(CollectionView collectionView, UICollectionView platform)
		{
			Assert.False(platform.AllowsSelection);
			platform.AllowsSelection = true;
			collectionView.Handler.UpdateValue(SelectableItemsView.IsItemTapEnabledMapperKey);
			Assert.True(platform.AllowsSelection);

			using var index = NSIndexPath.FromItemSection(0, 0);
			Assert.True(((UICollectionViewDelegate)platform.Delegate).ShouldSelectItem(platform, index));
			platform.SelectItem(index, false, UICollectionViewScrollPosition.None);
			collectionView.SelectedItem = "A";
			Assert.Equal(index, Assert.Single(platform.GetIndexPathsForSelectedItems()));
			collectionView.SelectedItem = null;
			Assert.Equal(index, Assert.Single(platform.GetIndexPathsForSelectedItems()));
			platform.DeselectItem(index, false);

			collectionView.ItemTappedCommand = new Command(() => { });
			Assert.False(((UICollectionViewDelegate)platform.Delegate).ShouldSelectItem(platform, index));
			collectionView.ItemTappedCommand = null;
			Assert.True(platform.AllowsSelection);
			Assert.True(((UICollectionViewDelegate)platform.Delegate).ShouldSelectItem(platform, index));

			collectionView.ItemTappedCommand = new Command(() => { });
			platform.AllowsSelection = false;
			collectionView.ItemTappedCommand = null;
			Assert.False(platform.AllowsSelection);

			collectionView.SelectionMode = SelectionMode.Single;
			platform.SelectItem(index, false, UICollectionViewScrollPosition.None);
			Assert.Single(platform.GetIndexPathsForSelectedItems());
			collectionView.ItemTappedCommand = new Command(() => { });
			collectionView.SelectionMode = SelectionMode.None;
			Assert.True(platform.AllowsSelection);
			Assert.Empty(platform.GetIndexPathsForSelectedItems());
			collectionView.ItemTappedCommand = null;
			Assert.False(platform.AllowsSelection);

			collectionView.SelectionMode = SelectionMode.Single;
			collectionView.ItemTappedCommand = new Command(() => { });
			platform.SelectItem(index, false, UICollectionViewScrollPosition.None);
			// A tap also reports the selection to the delegate, so SelectedItem owns this row.
			((UICollectionViewDelegate)platform.Delegate).ItemSelected(platform, index);
			Assert.Equal("A", collectionView.SelectedItem);
			collectionView.IsEnabled = false;
			// A disabled view turns native selection off (#27749), and UIKit then shows no selected row.
			// Disabling must still keep the app's selection.
			Assert.False(platform.AllowsSelection);
			Assert.Equal("A", collectionView.SelectedItem);
			collectionView.SelectionMode = SelectionMode.None;
			Assert.False(platform.AllowsSelection);
			collectionView.IsEnabled = true;
			Assert.True(platform.AllowsSelection);
			Assert.Empty(platform.GetIndexPathsForSelectedItems());
			collectionView.ItemTappedCommand = null;
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(false, true, true)]
		[InlineData(true, true, true)]
		public Task ItemTappedPreservesNativeSelectionMapping(bool useItems2, bool enableBeforeAttachment, bool mapIsEnabled)
		{
			EnsureHandlerCreated();
			return InvokeOnMainThreadAsync(() =>
			{
				var collectionView = CreateNativeSelectionCollectionView();
				if (enableBeforeAttachment)
					collectionView.ItemTappedCommand = new Command(() => { });

				var key = mapIsEnabled ? nameof(IView.IsEnabled) : nameof(SelectableItemsView.SelectionMode);
				IViewHandler handler;
				UICollectionView platform;
				if (useItems2)
				{
					var mapper = new PropertyMapper<CollectionView, CollectionViewHandler2>(CollectionViewHandler2.Mapper);
					mapper.AppendToMapping(key, (h, view) => h.Controller.CollectionView.AllowsSelection = view.IsEnabled);
					var items2 = new CollectionViewHandler2(mapper);
					handler = items2;
					Attach();
					platform = items2.Controller.CollectionView;
				}
				else
				{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
					var mapper = new PropertyMapper<CollectionView, CollectionViewHandler>(CollectionViewHandler.Mapper);
					mapper.AppendToMapping(key, (h, view) => h.Controller.CollectionView.AllowsSelection = view.IsEnabled);
					var legacy = new CollectionViewHandler(mapper);
					handler = legacy;
					Attach();
					platform = legacy.Controller.CollectionView;
#pragma warning restore CS0618
				}

				try
				{
					using var index = NSIndexPath.FromItemSection(0, 0);
					if (mapIsEnabled)
					{
						collectionView.IsEnabled = false;
						Assert.False(platform.AllowsSelection);
						collectionView.IsEnabled = true;
					}

					Assert.True(platform.AllowsSelection);
					collectionView.ItemTappedCommand = null;
					Assert.True(platform.AllowsSelection);
					Assert.True(((UICollectionViewDelegate)platform.Delegate).ShouldSelectItem(platform, index));
					if (mapIsEnabled)
						return;

					collectionView.SelectionMode = SelectionMode.Single;
					collectionView.SelectionMode = SelectionMode.None;
					collectionView.ItemTappedCommand = new Command(() => { });
					Assert.False(((UICollectionViewDelegate)platform.Delegate).ShouldSelectItem(platform, index));
					collectionView.ItemTappedCommand = null;
					Assert.True(platform.AllowsSelection);

					collectionView.SelectionMode = SelectionMode.Single;
					collectionView.ItemTappedCommand = new Command(() => { });
					collectionView.SelectionMode = SelectionMode.None;
					Assert.True(platform.AllowsSelection);
					Assert.False(((UICollectionViewDelegate)platform.Delegate).ShouldSelectItem(platform, index));
					platform.AllowsMultipleSelection = true;
					collectionView.ItemTappedCommand = null;
					Assert.True(platform.AllowsSelection);
					Assert.True(platform.AllowsMultipleSelection);
				}
				finally
				{
					handler.DisconnectHandler();
				}

				void Attach()
				{
					handler.SetMauiContext(MauiContext);
					collectionView.Handler = handler;
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ResolvingCellReuseIdsDoesNotAllocate(bool useItems2, bool useTemplate)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					RegisterCommonHandlers(handlers);
#pragma warning disable CS0618 // This test also covers the legacy handler.
					if (useItems2)
						handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					else
						handlers.AddHandler<CollectionView, CollectionViewHandler>();
#pragma warning restore CS0618
				});
			});

			var evenTemplate = new DataTemplate(() => new Label());
			var oddTemplate = new DataTemplate(() => new Label());
			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				WidthRequest = 300,
				ItemsSource = Enumerable.Range(0, 20).Select(i => new ReuseIdItem(i)).ToList(),
				ItemTemplate = useTemplate ? new EvenOddTemplateSelector(evenTemplate, oddTemplate) : null,
			};

			if (useItems2)
			{
				await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
					AssertReuseIds(
						handler.Controller.GetNativeCellReuseId,
						useTemplate ? $"{TemplatedCell2.ReuseId}.Vertical.{evenTemplate.Id}" : VerticalDefaultCell2.ReuseId,
						useTemplate ? $"{TemplatedCell2.ReuseId}.Vertical.{oddTemplate.Id}" : VerticalDefaultCell2.ReuseId));
			}
			else
			{
#pragma warning disable CS0618 // Type or member is obsolete
				await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
					AssertReuseIds(
						handler.Controller.GetNativeCellReuseId,
						useTemplate ? $"_maui_v_{evenTemplate.Id}" : VerticalDefaultCell.ReuseId,
						useTemplate ? $"_maui_v_{oddTemplate.Id}" : VerticalDefaultCell.ReuseId));
#pragma warning restore CS0618
			}

			static void AssertReuseIds(Func<NSIndexPath, NSString> resolve, string expectedEven, string expectedOdd)
			{
				var indexPaths = Enumerable.Range(0, 4).Select(i => NSIndexPath.FromItemSection(i, 0)).ToArray();
				var reuseIds = indexPaths.Select(resolve).ToArray();

				Assert.Equal(expectedEven, reuseIds[0].ToString());
				Assert.Equal(expectedOdd, reuseIds[1].ToString());
				Assert.Same(reuseIds[0], reuseIds[2]);
				Assert.Same(reuseIds[1], reuseIds[3]);

				var before = GC.GetAllocatedBytesForCurrentThread();
				for (var i = 0; i < 100; i++)
				{
					foreach (var indexPath in indexPaths)
						resolve(indexPath);
				}
				var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

				Assert.Equal(0L, allocated);
				Assert.Same(reuseIds[0], resolve(indexPaths[0]));
				GC.KeepAlive(indexPaths);
			}
		}

		class EvenOddTemplateSelector : DataTemplateSelector
		{
			readonly DataTemplate _even;
			readonly DataTemplate _odd;

			public EvenOddTemplateSelector(DataTemplate even, DataTemplate odd)
			{
				_even = even;
				_odd = odd;
			}

			protected override DataTemplate OnSelectTemplate(object item, BindableObject container) =>
				((ReuseIdItem)item).Index % 2 == 0 ? _even : _odd;
		}

		sealed record ReuseIdItem(int Index);

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ResolvingGroupHeaderAndFooterReuseIdsDoesNotAllocate(bool useItems2, bool useTemplates)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					RegisterCommonHandlers(handlers);
#pragma warning disable CS0618 // This test also covers the legacy handler.
					if (useItems2)
						handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					else
						handlers.AddHandler<CollectionView, CollectionViewHandler>();
#pragma warning restore CS0618
				});
			});

			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				WidthRequest = 300,
				IsGrouped = true,
				ItemsSource = Enumerable.Range(0, 5).Select(_ => new[] { "First", "Second" }).ToArray(),
				GroupHeaderTemplate = useTemplates ? new DataTemplate(() => new Label { Text = "Header" }) : null,
				GroupFooterTemplate = useTemplates ? new DataTemplate(() => new Label { Text = "Footer" }) : null,
			};

			if (useItems2)
			{
				await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
					AssertReuseIds(
						((GroupableItemsViewController2<ReorderableItemsView>)handler.Controller).DetermineViewReuseId,
						useTemplates
							? "Microsoft.Maui.Controls.VerticalSupplementaryGroupView2"
							: "Microsoft.Maui.Controls.VerticalDefaultSupplementaryGroupView2",
						expectedInstance: null));
			}
			else
			{
#pragma warning disable CS0618 // Type or member is obsolete
				await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
				{
					var expected = useTemplates ? VerticalSupplementaryView.ReuseId : VerticalDefaultSupplementalView.ReuseId;
					AssertReuseIds(
						((GroupableItemsViewController<ReorderableItemsView>)handler.Controller).DetermineViewReuseId,
						expected.ToString(),
						expected);
				});
#pragma warning restore CS0618
			}

			static void AssertReuseIds(Func<NSString, NSString> resolve, string expected, NSString expectedInstance)
			{
				var header = UICollectionElementKindSectionKey.Header;
				var footer = UICollectionElementKindSectionKey.Footer;
				var headerReuseId = resolve(header);

				Assert.Equal(expected, headerReuseId.ToString());
				Assert.Same(headerReuseId, resolve(footer));
				if (expectedInstance is not null)
					Assert.Same(expectedInstance, headerReuseId);

				var before = GC.GetAllocatedBytesForCurrentThread();
				for (var i = 0; i < 200; i++)
				{
					resolve(header);
					resolve(footer);
				}
				var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

				Assert.Equal(0L, allocated);
				Assert.Same(headerReuseId, resolve(header));
			}
		}

		[Fact]
		public Task UpdatingInactiveDefaultItemCellAccessibilityDoesNotAllocate() =>
			InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView { SelectionMode = SelectionMode.None };
				using var warmupCell = new DefaultCell2(CGRect.Empty);
				for (var i = 0; i < 100; i++)
					warmupCell.UpdateAccessibilityTraits(collectionView);

				using var cell = new DefaultCell2(CGRect.Empty);
				var before = GC.GetAllocatedBytesForCurrentThread();
				for (var i = 0; i < 100; i++)
					cell.UpdateAccessibilityTraits(collectionView);
				var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

				Assert.Equal(0L, allocated);

				cell.Label.IsAccessibilityElement = true;
				collectionView.SelectionMode = SelectionMode.Single;
				cell.UpdateAccessibilityTraits(collectionView);
				Assert.True(cell.Label.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Button));

				cell.UpdateAccessibilityTraits(collectionView, updateSelectionTraitForDefaultCell: false);
				Assert.True(cell.Label.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Button));

				collectionView.SelectionMode = SelectionMode.None;
				cell.UpdateAccessibilityTraits(collectionView);
				Assert.False(cell.Label.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Button));
			});

		[Theory]
		[InlineData(false, SelectionMode.None, true)]
		[InlineData(true, SelectionMode.None, true)]
		[InlineData(false, SelectionMode.Single, false)]
		[InlineData(true, SelectionMode.Single, false)]
		[InlineData(false, SelectionMode.Multiple, false)]
		[InlineData(true, SelectionMode.Multiple, false)]
		public async Task NewlyRealizedDefaultItemCellsExposeButtonTraitOnlyWithTapOptIn(bool useItems2, SelectionMode selectionMode, bool observeTaps)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "A", "B" },
				SelectionMode = selectionMode,
				ItemTappedCommand = observeTaps ? new Command(() => { }) : null
			};

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, async handler =>
			{
				var platform = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.CollectionView
					: ((CollectionViewHandler)collectionView.Handler).Controller.CollectionView;
				UILabel[] GetLabels() => useItems2
					? platform.VisibleCells.OfType<DefaultCell2>().Select(cell => cell.Label).ToArray()
					: platform.VisibleCells.OfType<DefaultCell>().Select(cell => cell.Label).ToArray();
#pragma warning restore CS0618
				await AssertHelpers.AssertEventually(() => GetLabels().Length == 2);
				var labels = GetLabels();

				foreach (var label in labels)
					Assert.Equal(observeTaps, label.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Button));

				if (!observeTaps)
				{
					collectionView.ItemTappedCommand = new Command(() => { });
					Assert.All(labels, label => Assert.True(label.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Button)));
					collectionView.ItemTappedCommand = null;
					Assert.All(labels, label => Assert.False(label.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Button)));
					return;
				}

				collectionView.IsEnabled = false;
				foreach (var label in labels)
					Assert.False(label.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Button));

				labels[0].AccessibilityTraits |= UIAccessibilityTrait.Button;
				collectionView.IsEnabled = true;
				foreach (var label in labels)
					Assert.True(label.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Button));

				collectionView.ItemTappedCommand = null;
				Assert.True(labels[0].AccessibilityTraits.HasFlag(UIAccessibilityTrait.Button));
				Assert.False(labels[1].AccessibilityTraits.HasFlag(UIAccessibilityTrait.Button));
			});
		}

		[Fact]
		public async Task TapOnlyCollectionViewDoesNotGiveGroupSupplementaryViewsAButtonTrait()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				handlers.AddHandler<Label, LabelHandler>();
			}));

			var headers = new List<Label>();
			var footers = new List<Label>();
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { new[] { "A" } },
				SelectionMode = SelectionMode.None,
				ItemTappedCommand = new Command(() => { }),
				GroupHeaderTemplate = CreateTemplate(headers, "Header"),
				GroupFooterTemplate = CreateTemplate(footers, "Footer"),
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.Controller.CollectionView;
				UIView InCollectionView(List<Label> labels) => labels
					.Select(label => label.Handler?.PlatformView as UIView)
					.FirstOrDefault(view => view is not null && view.IsDescendantOfView(platform));

				await AssertHelpers.AssertEventually(() =>
					InCollectionView(headers) is { IsAccessibilityElement: true } &&
					InCollectionView(footers) is { IsAccessibilityElement: true });

				Assert.False(InCollectionView(headers).AccessibilityTraits.HasFlag(UIAccessibilityTrait.Button));
				Assert.False(InCollectionView(footers).AccessibilityTraits.HasFlag(UIAccessibilityTrait.Button));
			});

			static DataTemplate CreateTemplate(List<Label> labels, string text) => new(() =>
			{
				var label = new Label { Text = text };
				SemanticProperties.SetDescription(label, text);
				labels.Add(label);
				return label;
			});
		}

		[Theory]
		[InlineData(SelectionMode.Single)]
		[InlineData(SelectionMode.Multiple)]
		public async Task ItemTappedReportsOnlyTheTappedItem(SelectionMode selectionMode)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "A", "B" },
				SelectionMode = selectionMode,
				ItemTemplate = new DataTemplate(() => new Label())
			};
			var taps = new List<object>();
			collectionView.ItemTapped += (s, e) => taps.Add(e.Item);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var uiCollectionView = handler.Controller.CollectionView;
				var collectionViewDelegate = (UICollectionViewDelegate)uiCollectionView.Delegate;
				var a = NSIndexPath.FromItemSection(0, 0);
				var b = NSIndexPath.FromItemSection(1, 0);

				// Each block is the sequence of callbacks UIKit makes for one tap or click
				async Task Tap(object expected, params Action[] callbacks)
				{
					var count = taps.Count;
					foreach (var callback in callbacks)
					{
						callback();
					}

					await AssertHelpers.AssertEventually(() => taps.Count > count, message: $"The tap on {expected} was not reported.");
					await Task.Delay(100);
					Assert.Equal(new[] { expected }, taps.Skip(count));
				}

				await Tap("A", () => collectionViewDelegate.ItemSelected(uiCollectionView, a));

				// Selecting another item also deselects the previous one: in Single mode, and on Mac Catalyst in
				// Multiple mode, where a plain click replaces the selection
				await Tap("B",
					() => collectionViewDelegate.ItemDeselected(uiCollectionView, a),
					() => collectionViewDelegate.ItemSelected(uiCollectionView, b));

				if (selectionMode == SelectionMode.Single)
				{
					// Tapping the selected item again
					await Tap("B", () => collectionViewDelegate.ItemSelected(uiCollectionView, b));
				}
				else
				{
					// Tapping a selected item deselects it
					await Tap("B", () => collectionViewDelegate.ItemDeselected(uiCollectionView, b));
				}
			});
		}

		[Theory]
		[InlineData(false, "clear")]
		[InlineData(true, "clear")]
		[InlineData(false, "replace-source")]
		[InlineData(true, "replace-source")]
		[InlineData(false, "replace-item")]
		[InlineData(true, "replace-item")]
		[InlineData(false, "remove-item")]
		[InlineData(true, "remove-item")]
		public async Task ItemTappedReportsSelectedRowWhenDeselectionChangesItemsSource(bool useItems2, string change)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var items = new List<string> { "A", "B" };
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				SelectionMode = SelectionMode.Multiple
			};
			collectionView.SelectedItems.Add("A");
			var taps = new List<object>();
			collectionView.ItemTapped += (_, e) => taps.Add(e.Item);
			collectionView.SelectionChanged += (_, e) =>
			{
				if (e.CurrentSelection.Count != 0)
					return;

				switch (change)
				{
					case "clear":
						collectionView.ItemsSource = null;
						break;
					case "replace-source":
						collectionView.ItemsSource = new[] { "C", "D" };
						break;
					case "replace-item":
						items[1] = "X";
						break;
					case "remove-item":
						items.RemoveAt(1);
						break;
				}
			};

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, async handler =>
			{
				var platform = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.CollectionView
					: ((CollectionViewHandler)collectionView.Handler).Controller.CollectionView;
#pragma warning restore CS0618
				var selectionDelegate = (UICollectionViewDelegate)platform.Delegate;
				using var a = NSIndexPath.FromItemSection(0, 0);
				using var b = NSIndexPath.FromItemSection(1, 0);
				Assert.True(selectionDelegate.ShouldSelectItem(platform, b));
				selectionDelegate.ItemDeselected(platform, a);
				Assert.Empty(collectionView.SelectedItems);
				selectionDelegate.ItemSelected(platform, b);

				// Drain the queue used to deliver ItemTapped, then assert the exact sequence.
				var drained = new TaskCompletionSource();
				CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => drained.SetResult());
				await drained.Task;
				Assert.Equal(new object[] { "B" }, taps);
				Assert.Empty(collectionView.SelectedItems);
			});
		}

		#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
		[Theory]
		[InlineData(false, SelectionMode.Single)]
		[InlineData(true, SelectionMode.Single)]
		[InlineData(false, SelectionMode.Multiple)]
		[InlineData(true, SelectionMode.Multiple)]
		public async Task PreparedGroupedTapDoesNotResolveTheDeselectedRow(bool useItems2, SelectionMode mode)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var first = new CountedGroup { "First" };
			var tapped = new[] { "Tapped" };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new IList[] { first, new[] { "Previous" }, tapped },
				SelectionMode = mode
			};
			if (mode == SelectionMode.Single)
				collectionView.SelectedItem = "Previous";
			else
				collectionView.SelectedItems.Add("Previous");
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, async handler =>
			{
				var platform = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.CollectionView
					: ((CollectionViewHandler)collectionView.Handler).Controller.CollectionView;
				var selectionDelegate = (UICollectionViewDelegate)platform.Delegate;
				using var previousIndex = NSIndexPath.FromItemSection(0, 1);
				using var tappedIndex = NSIndexPath.FromItemSection(0, 2);

				Assert.True(selectionDelegate.ShouldSelectItem(platform, tappedIndex));
				var countReads = first.CountReads;
				var checkedDeselection = false;
				collectionView.SelectionChanged += (_, args) =>
				{
					if (args.CurrentSelection.Count == 0)
					{
						Assert.Equal(countReads, first.CountReads);
						checkedDeselection = true;
					}
				};
				selectionDelegate.ItemDeselected(platform, previousIndex);
				if (mode == SelectionMode.Single)
					Assert.Equal(countReads, first.CountReads);
				else
					Assert.True(checkedDeselection);
				selectionDelegate.ItemSelected(platform, tappedIndex);

				var drained = new TaskCompletionSource();
				CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => drained.SetResult());
				await drained.Task;
				var tap = Assert.Single(taps);
				Assert.Same(tapped, tap.Group);
				Assert.Equal(5, tap.ItemIndex);
			});
		}

		sealed class CountedGroup : ArrayList
		{
			public int CountReads { get; private set; }

			public override int Count
			{
				get
				{
					CountReads++;
					return base.Count;
				}
			}
		}

		[Fact]
		public async Task ChangingGridSpanRetiresReplacedDeferredGroupSnapshot()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<CollectionView, CollectionViewHandler>()));

			var backing = new List<string> { "Original" };
			var deferred = backing.Where(_ => true);
			var groups = new List<IEnumerable<string>> { deferred };
			var layout = new GridItemsLayout(1, ItemsLayoutOrientation.Vertical);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				ItemsLayout = layout,
				ItemTappedCommand = new Command(() => { })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
			{
				var source = handler.Controller.ItemsSource;
				using var index = NSIndexPath.FromItemSection(0, 0);
				Assert.Equal("Original", source[index]);

				groups[0] = new[] { "Replacement" };
				layout.Span = 2;
				Assert.Equal("Replacement", source[index]);

				backing[0] = "Updated";
				groups[0] = deferred;
				Assert.Equal("Updated", source[index]);
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false, SelectionMode.None)]
		[InlineData(true, SelectionMode.None)]
		[InlineData(false, SelectionMode.Single)]
		[InlineData(true, SelectionMode.Single)]
		[InlineData(false, SelectionMode.Multiple)]
		[InlineData(true, SelectionMode.Multiple)]
		public async Task DeferredGroupMaterializationFollowsItemTappedOptIn(bool useItems2, SelectionMode selectionMode)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var backing = new List<string> { "A" };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { backing.Where(_ => true) },
				SelectionMode = selectionMode
			};

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, handler =>
			{
				var platform = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.CollectionView
					: ((CollectionViewHandler)collectionView.Handler).Controller.CollectionView;
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
				using var index = NSIndexPath.FromItemSection(0, 0);
				Assert.Equal("A", source[index]);
				backing[0] = "B";
				platform.ReloadData();
				Assert.Equal("B", source[index]);

				EventHandler<ItemTappedEventArgs> observer = (_, _) => { };
				collectionView.ItemTapped += observer;
				Assert.Equal("B", source[index]);
				backing[0] = "C";
				Assert.Equal("B", source[index]);
				collectionView.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);
				Assert.Equal("B", source[index]);

				if (selectionMode == SelectionMode.Single)
					collectionView.SelectedItem = source[index];
				else if (selectionMode == SelectionMode.Multiple)
					collectionView.SelectedItems.Add(source[index]);

				collectionView.ItemTapped -= observer;
				if (selectionMode != SelectionMode.None)
				{
					Assert.Equal("B", source[index]);
					if (selectionMode == SelectionMode.Single)
						collectionView.SelectedItem = null;
					else
						collectionView.SelectedItems.Clear();
				}

				backing[0] = "D";
				collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical);
				Assert.Equal("D", source[index]);
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GroupedNativeReloadReadsReplacementWithoutOuterNotification(bool useItems2)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var groups = new SuppressibleGroupCollection { new[] { "A" } };
			var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, handler =>
			{
				var platform = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.CollectionView
					: ((CollectionViewHandler)collectionView.Handler).Controller.CollectionView;
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
#pragma warning restore CS0618
				using var index = NSIndexPath.FromItemSection(0, 0);
				Assert.Equal("A", source[index]);

				var replacement = new ObservableCollection<string> { "B" };
				groups.SuppressNotifications = true;
				groups[0] = replacement;
				groups.SuppressNotifications = false;
				platform.ReloadData();
				platform.LayoutIfNeeded();

				Assert.Same(replacement, source.Group(index));
				Assert.Equal("B", source[index]);
				Assert.Equal(1, (int)platform.NumberOfItemsInSection(0));
				replacement.Add("C");
				Assert.Equal(2, (int)platform.NumberOfItemsInSection(0));
				return Task.CompletedTask;
			});
		}

		sealed class SuppressibleGroupCollection : ObservableCollection<IEnumerable>
		{
			public bool SuppressNotifications { get; set; }

			protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
			{
				if (!SuppressNotifications)
					base.OnCollectionChanged(e);
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task GroupedNativeReloadReadsReplacementAfterNotificationsWereSuppressed(bool useItems2, bool reloadWhileSuppressed)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var groups = new ObservableCollection<IEnumerable> { new[] { "A" } };
			var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, handler =>
			{
				var platform = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.CollectionView
					: ((CollectionViewHandler)collectionView.Handler).Controller.CollectionView;
				var source = Assert.IsAssignableFrom<IObservableItemsViewSource>(useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource);
#pragma warning restore CS0618
				using var index = NSIndexPath.FromItemSection(0, 0);
				Assert.Equal("A", source[index]);

				var replacement = new ObservableCollection<string> { "B" };
				source.ObserveChanges = false;
				groups[0] = replacement;
				if (!reloadWhileSuppressed)
					source.ObserveChanges = true;
				platform.ReloadData();
				platform.LayoutIfNeeded();
				Assert.Same(replacement, source.Group(index));
				Assert.Equal("B", source[index]);
				Assert.Equal(1, (int)platform.NumberOfItemsInSection(0));

				source.ObserveChanges = true;
				collectionView.ItemTappedCommand = new Command(() => { });
				Assert.Same(replacement, source.Group(index));
				replacement.Add("C");
				Assert.Equal(2, (int)platform.NumberOfItemsInSection(0));
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task NativeReloadReadsDeferredReplacementAfterNotificationsResume(bool useItems2, bool grouped)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var items = new NonListObservableSource();
			items.Items.Add("A");
			var collectionView = new CollectionView
			{
				IsGrouped = grouped,
				ItemsSource = grouped ? new[] { items } : items,
				ItemTappedCommand = new Command(() => { })
			};

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, handler =>
			{
				var platform = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.CollectionView
					: ((CollectionViewHandler)collectionView.Handler).Controller.CollectionView;
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
#pragma warning restore CS0618
				using var index = NSIndexPath.FromItemSection(0, 0);
				var observedSource = Assert.IsAssignableFrom<IObservableItemsViewSource>(
					grouped ? source.GroupItemsViewSource(index) : source);
				Assert.Equal("A", source[index]);

				observedSource.ObserveChanges = false;
				items.Items[0] = "B";
				observedSource.ObserveChanges = true;
				platform.ReloadData();
				platform.LayoutIfNeeded();

				Assert.Equal("B", source[index]);
				Assert.Equal(1, (int)platform.NumberOfItemsInSection(0));
				items.Items.Add("C");
				Assert.Equal(2, (int)platform.NumberOfItemsInSection(0));
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task NativeReloadBindsDeferredReplacementWhileNotificationsArePaused(bool useItems2, bool grouped)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));

			var items = new NonListObservableSource();
			items.Items.Add("A");
			var collectionView = new CollectionView
			{
				IsGrouped = grouped,
				ItemsSource = grouped ? new[] { items } : items,
				ItemTemplate = new DataTemplate(() => new Label { Text = "Row" }),
				SelectionMode = SelectionMode.Single
			};
			var taps = new List<object>();
			collectionView.ItemTapped += (_, args) => taps.Add(args.Item);

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, async handler =>
			{
				var platform = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.CollectionView
					: ((CollectionViewHandler)collectionView.Handler).Controller.CollectionView;
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
#pragma warning restore CS0618
				using var index = NSIndexPath.FromItemSection(0, 0);
				var observedSource = Assert.IsAssignableFrom<IObservableItemsViewSource>(
					grouped ? source.GroupItemsViewSource(index) : source);
				await AssertEventually(() => platform.CellForItem(index) is not null);
				Assert.Equal("A", DisplayedItem());

				observedSource.ObserveChanges = false;
				items.Items[0] = "B";
				platform.ReloadData();
				platform.LayoutIfNeeded();
				Assert.Equal("B", DisplayedItem());

				observedSource.ObserveChanges = true;
				((UICollectionViewDelegate)platform.Delegate).ItemSelected(platform, index);
				await AssertEventually(() => taps.Count > 0);
				Assert.Equal(DisplayedItem(), Assert.Single(taps));

				object DisplayedItem()
				{
					var cell = platform.CellForItem(index);
					var view = useItems2
						? Assert.IsAssignableFrom<TemplatedCell2>(cell).PlatformHandler.VirtualView
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
						: Assert.IsAssignableFrom<TemplatedCell>(cell).PlatformHandler.VirtualView;
#pragma warning restore CS0618
					return Assert.IsType<Label>(view).BindingContext;
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GroupedTapPolicyReloadDoesNotReplayPendingListAdd(bool useItems2)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var list = new ObservableCollection<string> { "A" };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new IEnumerable[] { new ObservableGeneratingGroup(), list }
			};
			UICollectionView platform = null!;
			list.CollectionChanged += (_, _) =>
			{
				if (collectionView.ItemTappedCommand is not null)
					return;

				collectionView.ItemTappedCommand = new Command(() => { });
				platform.LayoutIfNeeded();
				Assert.Equal(2, (int)platform.NumberOfItemsInSection(1));
			};

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, handler =>
			{
				platform = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.CollectionView
					: ((CollectionViewHandler)collectionView.Handler).Controller.CollectionView;
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
#pragma warning restore CS0618
				using var index = NSIndexPath.FromItemSection(1, 1);
				var child = Assert.IsType<ObservableItemsSource>(source.GroupItemsViewSource(index));
				Assert.Equal(1, child.Count);

				list.Add("B");
				Assert.Equal(2, child.Count);
				Assert.Equal("B", source[index]);
				Assert.Equal(2, (int)platform.NumberOfItemsInSection(1));

				list.Add("C");
				Assert.Equal(3, child.Count);
				Assert.Equal(3, (int)platform.NumberOfItemsInSection(1));
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task VisibilityReloadRetiresReplacedDeferredGroupSnapshot(bool useItems2)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var backing = new List<string> { "Original" };
			var deferred = backing.Where(_ => true);
			var groups = new List<IEnumerable<string>> { deferred };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				ItemTappedCommand = new Command(() => { })
			};

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, handler =>
			{
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
#pragma warning restore CS0618
				using var index = NSIndexPath.FromItemSection(0, 0);
				Assert.Equal("Original", source[index]);

				collectionView.IsVisible = false;
				groups[0] = new[] { "Replacement" };
				collectionView.IsVisible = true;
				Assert.Equal("Replacement", source[index]);

				collectionView.IsVisible = false;
				backing[0] = "Updated";
				groups[0] = deferred;
				collectionView.IsVisible = true;
				Assert.Equal("Updated", source[index]);
				return Task.CompletedTask;
			});
		}

		#pragma warning restore CS0618

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task ReplacingDeferredGroupReleasesCachedGroupAndItems(bool resetSibling, bool readReplacement)
		{
			var (controller, source, retiredGroup, retiredItem) = await InvokeOnMainThreadAsync(() => CreateReplacedDeferredGroup(resetSibling, readReplacement));
			try
			{
				await AssertionExtensions.WaitForGC(retiredGroup, retiredItem);
				GC.KeepAlive(source);
			}
			finally
			{
				await InvokeOnMainThreadAsync(() =>
				{
					source.Dispose();
					controller.Dispose();
				});
			}
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static (UICollectionViewController Controller, ObservableGroupedSource Source, WeakReference Group, WeakReference Item)
			CreateReplacedDeferredGroup(bool resetSibling, bool readReplacement)
		{
			var group = Enumerable.Range(0, 1).Select(_ => new object());
			var sibling = new ObservableCollection<object> { new object() };
			var groups = new List<IEnumerable<object>> { group, sibling };
			var controller = new UICollectionViewController(new UICollectionViewFlowLayout());
			controller.CollectionView.Hidden = true;
			var source = new ObservableGroupedSource(groups, controller, materializeDeferredGroups: true);
			using var index = NSIndexPath.FromItemSection(0, 0);
			var item = source[index];
			Assert.Same(item, source[index]);
			groups[0] = new[] { new object() };
			if (readReplacement)
			{
				Assert.Equal(1, source.ItemCountInGroup(0));
			}
			else if (resetSibling)
			{
				sibling.Clear();
				Assert.Empty(sibling);
			}
			else
			{
				source.InvalidateDeferredGroups();
				Assert.Same(((object[])groups[0])[0], source[index]);
			}
			return (controller, source, new WeakReference(group), new WeakReference(item));
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task ItemTappedSelectsTheMaterializedItemInADeferredGroup(bool useItems2, bool valueTypeGroup)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var generated = 0;
			var preceding = Enumerable.Range(0, 2).Select(_ =>
			{
				generated++;
				return new object();
			});
			var group = new GeneratingGroup(2);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = valueTypeGroup
					? new[] { new GeneratingGroup(2), group }
					: new IEnumerable[] { preceding, group.Cast<object>() },
				SelectionMode = SelectionMode.Single
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, e) => taps.Add(e);

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, async handler =>
			{
				var platform = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.CollectionView
					: ((CollectionViewHandler)collectionView.Handler).Controller.CollectionView;
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
#pragma warning restore CS0618
				var selectionDelegate = (UICollectionViewDelegate)platform.Delegate;
				using var index = NSIndexPath.FromItemSection(1, 1);
				Assert.Equal(2, source.ItemCountInGroup(0));
				var displayedItem = source[index];
				var countBeforeTap = generated;
				Assert.True(selectionDelegate.ShouldSelectItem(platform, index));
				selectionDelegate.ItemSelected(platform, index);

				var drained = new TaskCompletionSource();
				CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => drained.SetResult());
				await drained.Task;
				var tap = Assert.Single(taps);
				if (valueTypeGroup)
					// Assert.Equal compares enumerables by their items, which this group generates anew.
					Assert.True(group.Equals(Assert.IsType<GeneratingGroup>(tap.Group)));
				else
					Assert.Same(((IList)collectionView.ItemsSource)[1], tap.Group);
				Assert.Same(displayedItem, tap.Item);
				Assert.Same(displayedItem, collectionView.SelectedItem);
				Assert.Equal(5, tap.ItemIndex);
				Assert.Equal(countBeforeTap, generated);
			});
		}

		readonly struct GeneratingGroup(int count) : IEnumerable
		{
			public IEnumerator GetEnumerator() => Enumerable.Range(0, count).Select(_ => new object()).GetEnumerator();
		}

		#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
		[Theory]
		[InlineData(false, false, true, SelectionMode.Multiple)]
		[InlineData(true, false, true, SelectionMode.Multiple)]
		[InlineData(false, true, true, SelectionMode.Multiple)]
		[InlineData(true, true, true, SelectionMode.Multiple)]
		[InlineData(false, true, false, SelectionMode.Multiple)]
		[InlineData(true, true, false, SelectionMode.Multiple)]
		[InlineData(false, false, true, SelectionMode.Single)]
		[InlineData(true, true, false, SelectionMode.Single)]
		public async Task ProjectedItemSelectionSurvivesLayoutAndTapObserverChanges(
			bool useItems2, bool notifyingSource, bool isGrouped, SelectionMode selectionMode)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var items = notifyingSource ? (IEnumerable)new ObservableGeneratingGroup() : new GeneratingGroup(2);
			var collectionView = new CollectionView
			{
				IsGrouped = isGrouped,
				ItemsSource = isGrouped ? new[] { items } : items,
				SelectionMode = selectionMode
			};
			var taps = new List<ItemTappedEventArgs>();
			EventHandler<ItemTappedEventArgs> observer = (_, args) => taps.Add(args);
			collectionView.ItemTapped += observer;

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, async handler =>
			{
				var platform = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.CollectionView
					: ((CollectionViewHandler)collectionView.Handler).Controller.CollectionView;
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
				var selectionDelegate = (UICollectionViewDelegate)platform.Delegate;
				using var index = NSIndexPath.FromItemSection(0, 0);
				var item = source[index];
				Assert.True(selectionDelegate.ShouldSelectItem(platform, index));
				selectionDelegate.ItemSelected(platform, index);
				Assert.Same(item, SelectedItem());

				var drained = new TaskCompletionSource();
				CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => drained.SetResult());
				await drained.Task;
				var tap = Assert.Single(taps);
				Assert.Same(item, tap.Item);
				Assert.Equal(isGrouped ? 1 : 0, tap.ItemIndex);

				collectionView.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);
				Assert.Same(item, source[index]);

				var selectionChanges = 0;
				collectionView.SelectionChanged += (_, _) => selectionChanges++;
				collectionView.ItemTapped -= observer;
				Assert.Same(item, source[index]);
				collectionView.ItemTapped += observer;
				Assert.Same(item, source[index]);
				Assert.Same(item, SelectedItem());
				Assert.Equal(0, selectionChanges);
				if (selectionMode == SelectionMode.Single)
					return;

				if (items is ObservableGeneratingGroup notifying)
				{
					NotifyCollectionChangedAction? updateAction = null;
					var observableSource = Assert.IsType<ObservableItemsSource>(
						isGrouped ? source.GroupItemsViewSource(index) : source);
					observableSource.CollectionViewUpdating += (_, args) => updateAction = args.Action;

					notifying.ReplaceLastItem();
					Assert.Same(item, source[index]);
					Assert.Same(item, SelectedItem());
					Assert.Equal(NotifyCollectionChangedAction.Replace, updateAction);
				}

				((UICollectionViewDelegate)platform.Delegate).ItemDeselected(platform, index);
				Assert.Empty(collectionView.SelectedItems);

				if (items is ObservableGeneratingGroup observable)
				{
					var currentDelegate = (UICollectionViewDelegate)platform.Delegate;
					using var lastIndex = NSIndexPath.FromItemSection(1, 0);
					var previousLastItem = source[lastIndex];
					Assert.True(currentDelegate.ShouldSelectItem(platform, lastIndex));
					observable.ReplaceLastItem();
					Assert.NotSame(previousLastItem, source[lastIndex]);
					currentDelegate.ItemSelected(platform, lastIndex);
					Assert.Empty(collectionView.SelectedItems);
				}

				object SelectedItem() => selectionMode == SelectionMode.Single
					? collectionView.SelectedItem
					: Assert.Single(collectionView.SelectedItems);
			});
		}
		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task ChangingTapObservationBeforeQueuedGroupRemovalKeepsDisplayedSectionsReadable(
			bool useItems2, bool enableTaps)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var groups = new ObservableCollection<IEnumerable>
			{
				new ObservableGeneratingGroup(),
				new[] { "Second section" }.Where(_ => true)
			};
			var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
			EventHandler<ItemTappedEventArgs> observer = (_, _) => { };
			if (!enableTaps)
				collectionView.ItemTapped += observer;

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, async handler =>
			{
				var controller = useItems2
					? (UICollectionViewController)((CollectionViewHandler2)collectionView.Handler).Controller
					: ((CollectionViewHandler)collectionView.Handler).Controller;
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
				using var last = NSIndexPath.FromItemSection(0, 1);
				Assert.Equal("Second section", source[last]);

				var worker = new System.Threading.Thread(() => groups.RemoveAt(1));
				worker.Start();
				Assert.True(worker.Join(TimeSpan.FromSeconds(10)));

				if (enableTaps)
					collectionView.ItemTapped += observer;
				else
					collectionView.ItemTapped -= observer;
				Assert.Equal(2, source.GroupCount);
				Assert.Equal(1, source.ItemCountInGroup(1));
				Assert.Equal("Second section", source[last]);
				controller.CollectionView.LayoutIfNeeded();

				await AssertEventually(() => source.GroupCount == 1);
				Assert.Equal(2, source.ItemCount);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task LayoutReloadBeforeAppliedGroupInsertKeepsSelectedProjectedRow(bool useItems2, bool reloadInEarlierSubscriber)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var groups = new ObservableCollection<IEnumerable> { new ObservableGeneratingGroup() };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				SelectionMode = SelectionMode.Multiple,
				ItemTemplate = new DataTemplate(() => new Label { Text = "Row" })
			};
			collectionView.ItemTapped += (_, _) => { };
			if (reloadInEarlierSubscriber)
				groups.CollectionChanged += (_, _) => ReloadWithGrid();

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, async handler =>
			{
				var platform = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.CollectionView
					: ((CollectionViewHandler)collectionView.Handler).Controller.CollectionView;
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
				using var initial = NSIndexPath.FromItemSection(0, 0);
				var selected = source[initial];
				var selectionDelegate = (UICollectionViewDelegate)platform.Delegate;
				Assert.True(selectionDelegate.ShouldSelectItem(platform, initial));
				selectionDelegate.ItemSelected(platform, initial);
				Assert.Same(selected, Assert.Single(collectionView.SelectedItems));

				if (reloadInEarlierSubscriber)
				{
					groups.Insert(0, new[] { "Prefix" });
				}
				else
				{
					var worker = new System.Threading.Thread(() => groups.Insert(0, new[] { "Prefix" }));
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
					Assert.Equal(1, source.GroupCount);
					ReloadWithGrid();
					Assert.Same(selected, source[initial]);
				}

				await AssertEventually(() => source.GroupCount == 2);
				using var moved = NSIndexPath.FromItemSection(0, 1);
				Assert.Same(selected, source[moved]);
				((UICollectionViewDelegate)platform.Delegate).ItemDeselected(platform, moved);
				Assert.Empty(collectionView.SelectedItems);
			});

			void ReloadWithGrid() => collectionView.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task RemovingTapObserverDuringReplacementClickPreservesIncomingSelection(bool useItems2, bool completeClick)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { Enumerable.Range(0, 2).Select(_ => new object()) },
				SelectionMode = SelectionMode.Multiple
			};
			var taps = new List<ItemTappedEventArgs>();
			EventHandler<ItemTappedEventArgs> observer = (_, args) => taps.Add(args);
			collectionView.ItemTapped += observer;

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, async handler =>
			{
				var platform = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.CollectionView
					: ((CollectionViewHandler)collectionView.Handler).Controller.CollectionView;
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
				var selectionDelegate = (UICollectionViewDelegate)platform.Delegate;
				using var first = NSIndexPath.FromItemSection(0, 0);
				using var second = NSIndexPath.FromItemSection(1, 0);
				var incoming = source[second];
				platform.SelectItem(first, false, UICollectionViewScrollPosition.None);
				selectionDelegate.ItemSelected(platform, first);
				Assert.Same(source[first], Assert.Single(collectionView.SelectedItems));
				await DrainTap();
				Assert.Single(taps);

				collectionView.SelectionChanged += (_, args) =>
				{
					if (args.CurrentSelection.Count == 0)
						collectionView.ItemTapped -= observer;
				};
				Assert.True(selectionDelegate.ShouldSelectItem(platform, second));
				platform.DeselectItem(first, false);
				selectionDelegate.ItemDeselected(platform, first);
				Assert.Empty(collectionView.SelectedItems);
				if (completeClick)
				{
					platform.SelectItem(second, false, UICollectionViewScrollPosition.None);
					selectionDelegate.ItemSelected(platform, second);
					Assert.Same(incoming, Assert.Single(collectionView.SelectedItems));
				}

				await DrainTap();
				Assert.Single(taps);
				if (completeClick)
				{
					Assert.Same(incoming, source[second]);
					collectionView.SelectedItems.Clear();
				}
				Assert.NotSame(incoming, source[second]);
			});

			static Task DrainTap()
			{
				var drained = new TaskCompletionSource();
				CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => drained.SetResult());
				return drained.Task;
			}
		}
		#pragma warning restore CS0618

		[Theory]
		[InlineData(NotifyCollectionChangedAction.Add)]
		[InlineData(NotifyCollectionChangedAction.Remove)]
		[InlineData(NotifyCollectionChangedAction.Reset)]
		public Task MainThreadOuterEditDoesNotReplayAnOlderSnapshot(NotifyCollectionChangedAction action)
		{
			return InvokeOnMainThreadAsync(async () =>
			{
				var retired = new[] { "Retired" };
				var groups = new ObservableCollection<IEnumerable> { new ObservableGeneratingGroup(), retired };
				using var controller = new UICollectionViewController(new UICollectionViewFlowLayout());
				controller.CollectionView.Hidden = true;
				using var source = new ObservableGroupedSource(groups, controller, materializeDeferredGroups: true);
				using var first = NSIndexPath.FromItemSection(0, 0);
				var displayed = source[first];
				var worker = new System.Threading.Thread(() => groups.Add(new[] { "Worker" }));
				worker.Start();
				Assert.True(worker.Join(TimeSpan.FromSeconds(10)));

				if (action == NotifyCollectionChangedAction.Remove)
					Assert.True(groups.Remove(retired));
				else if (action == NotifyCollectionChangedAction.Reset)
					groups.Clear();
				var finalGroup = new ObservableCollection<string> { "Main" };
				groups.Add(finalGroup);
				var drained = new TaskCompletionSource();
				NSRunLoop.Main.BeginInvokeOnMainThread(() => drained.SetResult());
				await drained.Task;

				using var last = NSIndexPath.FromItemSection(0, groups.Count - 1);
				Assert.Equal(groups.Count, source.GroupCount);
				if (action != NotifyCollectionChangedAction.Reset)
					Assert.Same(displayed, source[first]);
				Assert.Same(finalGroup, source.Group(last));
				Assert.NotNull(source.GroupItemsViewSource(last));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task QueuedProjectedInsertsSurviveGroupTrackingChanges(bool prependSibling)
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ObservableGeneratingGroup();
				var groups = new ObservableCollection<IEnumerable> { group };
				using var controller = new UICollectionViewController(new UICollectionViewFlowLayout());
				controller.CollectionView.Hidden = true;
				using var source = new ObservableGroupedSource(groups, controller, materializeDeferredGroups: true);
				using var originalIndex = NSIndexPath.FromItemSection(0, 0);
				var survivor = source[originalIndex];
				var worker = new System.Threading.Thread(() =>
				{
					group.InsertFirst(2);
					group.InsertFirst(3);
				});
				worker.Start();
				Assert.True(worker.Join(TimeSpan.FromSeconds(10)));

				var section = prependSibling ? 1 : 0;
				groups.Insert(prependSibling ? 0 : 1, new[] { "Sibling" });

				await AssertEventually(() => source.ItemCountInGroup(section) == 4);
				using var first = NSIndexPath.FromItemSection(0, section);
				using var second = NSIndexPath.FromItemSection(1, section);
				using var third = NSIndexPath.FromItemSection(2, section);
				Assert.Equal("Item 3", source[first].ToString());
				Assert.Equal("Item 2", source[second].ToString());
				Assert.Same(survivor, source[third]);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task QueuedProjectedInsertSurvivesOuterEdits(bool valueTypeGroup)
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ObservableGeneratingGroup();
				var wrapped = new ObservableGeneratingGroupValue(group);
				var groups = new ObservableCollection<IEnumerable> { group };
				var valueGroups = new ObservableCollection<ObservableGeneratingGroupValue> { wrapped };
				using var controller = new UICollectionViewController(new UICollectionViewFlowLayout());
				controller.CollectionView.Hidden = true;
				using var source = new ObservableGroupedSource(valueTypeGroup ? valueGroups : groups, controller, materializeDeferredGroups: true);
				using var originalIndex = NSIndexPath.FromItemSection(0, 0);
				var survivor = source[originalIndex];
				var worker = new System.Threading.Thread(() =>
				{
					if (!valueTypeGroup)
					{
						groups.Insert(0, new[] { "First" });
						groups.Insert(0, new[] { "Second" });
					}
					group.InsertFirst(2);
				});
				worker.Start();
				Assert.True(worker.Join(TimeSpan.FromSeconds(10)));

				if (valueTypeGroup)
					valueGroups.Add(new ObservableGeneratingGroupValue(new ObservableGeneratingGroup()));

				var section = valueTypeGroup ? 0 : 2;
				await AssertEventually(() => source.GroupCount == (valueTypeGroup ? 2 : 3) && source.ItemCountInGroup(section) == 3);
				using var first = NSIndexPath.FromItemSection(0, section);
				using var second = NSIndexPath.FromItemSection(1, section);
				Assert.Equal("Item 2", source[first].ToString());
				Assert.Same(survivor, source[second]);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task FirstGroupMaterializationDoesNotReplayQueuedInsert(bool nonNotifyingSibling)
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ObservableGeneratingGroup();
				IEnumerable sibling = nonNotifyingSibling ? new[] { "Sibling" } : new ObservableCollection<string> { "Sibling" };
				var groups = new ObservableCollection<IEnumerable> { sibling };
				using var controller = new UICollectionViewController(new UICollectionViewFlowLayout());
				controller.CollectionView.Hidden = true;
				using var source = new ObservableGroupedSource(groups, controller, materializeDeferredGroups: true);
				groups.Add(group);

				var drained = new TaskCompletionSource();
				var worker = new System.Threading.Thread(() =>
				{
					group.InsertFirst(2);
					ApplicationModel.MainThread.BeginInvokeOnMainThread(drained.SetResult);
				});
				worker.Start();
				Assert.True(worker.Join(TimeSpan.FromSeconds(10)));

				using var first = NSIndexPath.FromItemSection(0, 1);
				Assert.Equal(3, source.ItemCountInGroup(1));
				var projected = source[first];
				Assert.Equal("Item 2", projected.ToString());
				await drained.Task.WaitAsync(TimeSpan.FromSeconds(10));

				Assert.Equal(3, source.ItemCountInGroup(1));
				Assert.Equal(3, source.GroupItemsViewSource(first).ItemCount);
				Assert.Same(projected, source[first]);

				group.InsertFirst(3);
				Assert.Equal(4, source.ItemCountInGroup(1));
				Assert.Equal(4, source.GroupItemsViewSource(first).ItemCount);
				Assert.Equal("Item 3", source[first].ToString());
				using var second = NSIndexPath.FromItemSection(1, 1);
				Assert.Same(projected, source[second]);

				if (nonNotifyingSibling)
				{
					groups.Add(group);
					using var duplicate = NSIndexPath.FromItemSection(0, 2);
					var duplicateRow = source[duplicate];
					var firstChild = source.GroupItemsViewSource(first);
					var duplicateChild = source.GroupItemsViewSource(duplicate);
					Assert.NotSame(firstChild, duplicateChild);

					groups.Move(1, 2);

					Assert.Same(duplicateChild, source.GroupItemsViewSource(first));
					Assert.Same(firstChild, source.GroupItemsViewSource(duplicate));
					Assert.Same(duplicateRow, source[first]);
				}
			});
		}

		readonly struct ObservableGeneratingGroupValue(ObservableGeneratingGroup group) : IEnumerable, System.Collections.Specialized.INotifyCollectionChanged
		{
			public event System.Collections.Specialized.NotifyCollectionChangedEventHandler CollectionChanged
			{
				add => group.CollectionChanged += value;
				remove => group.CollectionChanged -= value;
			}

			public IEnumerator GetEnumerator() => group.GetEnumerator();
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, true, false)]
		[InlineData(false, true, true)]
		[InlineData(true, true, true)]
		public async Task QueuedProjectedInsertsDispatchThroughTheCollectionViewHandler(bool useItems2, bool secondEditOnUIThread, bool grouped)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var items = new ObservableGeneratingGroup();
			var collectionView = new CollectionView { IsGrouped = grouped, ItemsSource = grouped ? new[] { items } : items };
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, async handler =>
			{
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
#pragma warning restore CS0618
				using var first = NSIndexPath.FromItemSection(0, 0);
				var survivor = source[first];
				var worker = new System.Threading.Thread(() =>
				{
					items.InsertFirst(2);
					if (!secondEditOnUIThread)
						items.InsertFirst(3);
				});
				worker.Start();
				Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
				if (secondEditOnUIThread)
					items.InsertFirst(3);

				Assert.Equal(2, source.ItemCount);
				await AssertEventually(() => source.ItemCount == 4);
				using var second = NSIndexPath.FromItemSection(1, 0);
				using var third = NSIndexPath.FromItemSection(2, 0);
				Assert.Equal("Item 3", source[first].ToString());
				Assert.Equal("Item 2", source[second].ToString());
				Assert.Same(survivor, source[third]);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task QueuedProjectedResetThenInsertDoesNotDuplicateRow(bool useItems2, bool grouped)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var items = new ObservableGeneratingGroup();
			var collectionView = new CollectionView { IsGrouped = grouped, ItemsSource = grouped ? new[] { items } : items };
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, async handler =>
			{
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
#pragma warning restore CS0618
				using var first = NSIndexPath.FromItemSection(0, 0);
				Assert.Equal(2, source.ItemCount);
				Assert.Equal("Item 0", source[first].ToString());

				var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var resetCount = -1;
				var worker = new System.Threading.Thread(() =>
				{
					items.Clear();
					// Observe the reset before the queued insert can hide a premature rematerialization.
					NSRunLoop.Main.BeginInvokeOnMainThread(() => resetCount = source.ItemCount);
					items.InsertFirst(2);
					NSRunLoop.Main.BeginInvokeOnMainThread(drained.SetResult);
				});
				worker.Start();
				Assert.True(worker.Join(TimeSpan.FromSeconds(10)));

				await drained.Task.WaitAsync(TimeSpan.FromSeconds(10));

				Assert.Equal(0, resetCount);
				Assert.Equal(1, source.ItemCount);
				Assert.Equal("Item 2", source[first].ToString());
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task EnablingItemTappedDoesNotReplayQueuedInsert(bool useItems2, bool grouped)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var items = new ObservableGeneratingGroup();
			var collectionView = new CollectionView { IsGrouped = grouped, ItemsSource = grouped ? new[] { items } : items };
			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, async handler =>
			{
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
#pragma warning restore CS0618
				var drained = new TaskCompletionSource();
				var worker = new System.Threading.Thread(() =>
				{
					items.InsertFirst(2);
					ApplicationModel.MainThread.BeginInvokeOnMainThread(drained.SetResult);
				});
				worker.Start();
				Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
				if (!grouped)
					Assert.Equal(2, source.ItemCount);

				collectionView.ItemTapped += (_, _) => { };
				Assert.Equal(3, source.ItemCount);
				await drained.Task.WaitAsync(TimeSpan.FromSeconds(10));

				Assert.Equal(3, source.ItemCount);
				using var first = NSIndexPath.FromItemSection(0, 0);
				using var second = NSIndexPath.FromItemSection(1, 0);
				if (grouped)
					Assert.Equal(3, source.GroupItemsViewSource(first).ItemCount);
				Assert.Equal("Item 2", source[first].ToString());
				Assert.Equal("Item 0", source[second].ToString());
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		public async Task EnablingTapCommandBeforeSourceReceivesEditDoesNotReplayTheChange(bool useItems2, bool withQueuedInsert, bool remove)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var items = new ObservableGeneratingGroup();
			var collectionView = new CollectionView { ItemsSource = items };
			var command = new Command(() => { });
			items.CollectionChanged += (_, _) =>
			{
				if (ApplicationModel.MainThread.IsMainThread && collectionView.ItemTappedCommand is null)
					collectionView.ItemTappedCommand = command;
			};

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, async handler =>
			{
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
#pragma warning restore CS0618
				using var first = NSIndexPath.FromItemSection(0, 0);
				using var second = NSIndexPath.FromItemSection(1, 0);
				using var third = NSIndexPath.FromItemSection(2, 0);
				if (withQueuedInsert)
				{
					var worker = new System.Threading.Thread(() => items.InsertFirst(4));
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
				}

				if (remove)
					items.RemoveFirst();
				else
					items.InsertFirst(2);

				if (withQueuedInsert)
				{
					var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					NSRunLoop.Main.BeginInvokeOnMainThread(drained.SetResult);
					await drained.Task.WaitAsync(TimeSpan.FromSeconds(10));
				}
				var expectedCount = remove ? 1 : withQueuedInsert ? 4 : 3;
				Assert.Equal(expectedCount, source.ItemCount);
				Assert.Equal(remove ? "Item 1" : "Item 2", source[first].ToString());
				if (!remove)
				{
					Assert.Equal(withQueuedInsert ? "Item 4" : "Item 0", source[second].ToString());
					Assert.Equal(withQueuedInsert ? "Item 0" : "Item 1", source[third].ToString());
				}

				items.InsertFirst(3);

				Assert.Equal(expectedCount + 1, source.ItemCount);
				Assert.Equal("Item 3", source[first].ToString());
				Assert.Equal(remove ? "Item 1" : "Item 2", source[second].ToString());
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		[InlineData(false, true, false)]
		[InlineData(true, true, false)]
		[InlineData(false, true, true)]
		[InlineData(true, true, true)]
		public async Task FirstMoveAfterTapOptInKeepsProjectedSelection(bool useItems2, bool grouped, bool moveSelectedRow)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var items = new ObservableGeneratingGroup();
			items.InsertFirst(2);
			var view = new CollectionView
			{
				IsGrouped = grouped,
				ItemsSource = grouped ? new[] { items } : items,
				SelectionMode = SelectionMode.Multiple,
				ItemTemplate = new DataTemplate(() => new Label { Text = "Row" })
			};

			await CreateHandlerAndAddToWindow<IElementHandler>(view, handler =>
			{
				var platform = useItems2
					? ((CollectionViewHandler2)view.Handler).Controller.CollectionView
					: ((CollectionViewHandler)view.Handler).Controller.CollectionView;
				var source = useItems2
					? ((CollectionViewHandler2)view.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)view.Handler).Controller.ItemsSource;
				view.ItemTapped += (_, _) => { };
				using var first = NSIndexPath.FromItemSection(0, 0);
				using var second = NSIndexPath.FromItemSection(1, 0);
				using var third = NSIndexPath.FromItemSection(2, 0);
				var selected = source[first];
				var selectionDelegate = (UICollectionViewDelegate)platform.Delegate;
				Assert.True(selectionDelegate.ShouldSelectItem(platform, first));
				selectionDelegate.ItemSelected(platform, first);
				Assert.Same(selected, Assert.Single(view.SelectedItems));

				items.Move(moveSelectedRow ? 0 : 1, 2);

				var selectedPosition = moveSelectedRow ? third : first;
				// [2, 0, 1] becomes [0, 1, 2] or [2, 1, 0]: either move leaves Item 1 in the middle.
				Assert.Equal("Item 1", source[second].ToString());
				Assert.Same(selected, source[selectedPosition]);
				selectionDelegate.ItemDeselected(platform, selectedPosition);
				Assert.Empty(view.SelectedItems);
				return Task.CompletedTask;
			});
#pragma warning restore CS0618
		}

		[Theory]
		[InlineData(false, true, false, false)]
		[InlineData(true, true, false, false)]
		[InlineData(false, false, true, false)]
		[InlineData(true, false, true, false)]
		[InlineData(false, true, true, false)]
		[InlineData(true, true, true, false)]
		[InlineData(false, false, true, true)]
		[InlineData(true, false, true, true)]
		public async Task ChangingTapPolicyBeforeSourceReceivesGroupedInsertOrMoveKeepsProjectedRows(bool useItems2, bool grouped, bool move, bool disableTaps)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var items = new ObservableGeneratingGroup();
			items.InsertFirst(2);
			var view = new CollectionView { IsGrouped = grouped, ItemsSource = grouped ? new[] { items } : items };
			var command = new Command(() => { });
			if (disableTaps)
				view.ItemTappedCommand = command;

			UICollectionView nativeView = null;
			var policyChanged = false;
			items.CollectionChanged += (_, _) =>
			{
				if (!policyChanged)
				{
					policyChanged = true;
					view.ItemTappedCommand = disableTaps ? null : command;
					nativeView.LayoutIfNeeded();
				}
			};

			await CreateHandlerAndAddToWindow<IElementHandler>(view, handler =>
			{
				var controller = useItems2
					? (UICollectionViewController)((CollectionViewHandler2)view.Handler).Controller
					: ((CollectionViewHandler)view.Handler).Controller;
				var source = useItems2
					? ((CollectionViewHandler2)view.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)view.Handler).Controller.ItemsSource;
				nativeView = controller.CollectionView;

				if (move)
				{
					items.Move(0, 2);
					AssertRows(["Item 0", "Item 1", "Item 2"]);
					items.Move(2, 0);
					AssertRows(["Item 2", "Item 0", "Item 1"]);
				}
				else
				{
					items.InsertFirst(3);
					AssertRows(["Item 3", "Item 2", "Item 0", "Item 1"]);
					items.InsertFirst(4);
					AssertRows(["Item 4", "Item 3", "Item 2", "Item 0", "Item 1"]);
				}
				return Task.CompletedTask;

				void AssertRows(string[] expected)
				{
					Assert.Equal(expected.Length, source.ItemCountInGroup(0));
					Assert.Equal((nint)expected.Length, nativeView.NumberOfItemsInSection(0));
					for (int i = 0; i < expected.Length; i++)
					{
						using var path = NSIndexPath.FromItemSection(i, 0);
						Assert.Equal(expected[i], source[path].ToString());
					}
				}
			});
#pragma warning restore CS0618
		}

		sealed class ObservableGeneratingGroup : IEnumerable, System.Collections.Specialized.INotifyCollectionChanged
		{
			readonly ObservableCollection<int> _items = new() { 0, 1 };

			public void ReplaceLastItem() => _items[^1]++;
			public void InsertFirst(int item) => _items.Insert(0, item);
			public void RemoveFirst() => _items.RemoveAt(0);
			public void Move(int from, int to) => _items.Move(from, to);
			public void Clear() => _items.Clear();

			public event System.Collections.Specialized.NotifyCollectionChangedEventHandler CollectionChanged
			{
				add => _items.CollectionChanged += value;
				remove => _items.CollectionChanged -= value;
			}

			public IEnumerator GetEnumerator() => _items.Select(item => new ProjectedGroupRow(item)).GetEnumerator();

			sealed class ProjectedGroupRow(int item)
			{
				public override string ToString() => $"Item {item}";
			}
		}

		[Fact]
		public async Task MovingTwoItemsToTheEndReloadsTheVisibleRange()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<CollectionView, CollectionViewHandler2>()));
			var items = new RangeMovableItems { "A", "B", "C", "D", "E" };
			var collectionView = new CollectionView { ItemsSource = items };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.Controller.CollectionView;
				await AssertEventually(() => platform.VisibleCells.Length == 5);
				Assert.Equal("B", GetLabel(1));

				items.MoveRange(oldIndex: 1, newIndex: 3, count: 2);

				await AssertEventually(() => GetLabel(1) == "D" && GetLabel(4) == "C");
				Assert.Equal(new[] { "A", "D", "E", "B", "C" }, Enumerable.Range(0, 5).Select(GetLabel));

				string GetLabel(int row)
				{
					using var index = NSIndexPath.FromItemSection(row, 0);
					return (platform.CellForItem(index) as DefaultCell2)?.Label.Text;
				}
			});
		}

		sealed class RangeMovableItems : ObservableCollection<string>
		{
			public void MoveRange(int oldIndex, int newIndex, int count)
			{
				var moved = new List<string>(count);
				for (int i = 0; i < count; i++)
				{
					moved.Add(Items[oldIndex]);
					Items.RemoveAt(oldIndex);
				}
				for (int i = 0; i < count; i++)
					Items.Insert(newIndex + i, moved[i]);

				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, moved, newIndex, oldIndex));
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task InsertingAGroupPreservesTheDisplayedDeferredRows(bool useItems2, bool offWindow)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var group = Enumerable.Range(0, 2).Select(_ => new object());
			var groups = new ObservableCollection<IEnumerable> { group };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				SelectionMode = SelectionMode.Multiple
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, e) => taps.Add(e);

			await CreateHandlerAndAddToWindow<IElementHandler>(collectionView, async handler =>
			{
				var platform = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.CollectionView
					: ((CollectionViewHandler)collectionView.Handler).Controller.CollectionView;
				var source = useItems2
					? ((CollectionViewHandler2)collectionView.Handler).Controller.ItemsSource
					: ((CollectionViewHandler)collectionView.Handler).Controller.ItemsSource;
#pragma warning restore CS0618
				var selectionDelegate = (UICollectionViewDelegate)platform.Delegate;
				using var originalIndex = NSIndexPath.FromItemSection(0, 0);
				var displayedItem = source[originalIndex];
				platform.SelectItem(originalIndex, false, UICollectionViewScrollPosition.None);
				selectionDelegate.ItemSelected(platform, originalIndex);
				Assert.Same(displayedItem, Assert.Single(collectionView.SelectedItems));
				await DrainTap();

				using var movedIndex = NSIndexPath.FromItemSection(0, 1);
				if (offWindow)
				{
					var parent = platform.Superview;
					Assert.NotNull(parent);
					platform.RemoveFromSuperview();
					try
					{
						Assert.Null(platform.Window);
						groups.Insert(0, new[] { "New row" });
						Assert.Same(displayedItem, source[movedIndex]);
					}
					finally
					{
						parent.AddSubview(platform);
					}
				}
				else
				{
					groups.Insert(0, new[] { "New row" });
				}
				Assert.Same(displayedItem, source[movedIndex]);
				Assert.Equal(movedIndex, source.GetIndexForItem(displayedItem));
				platform.DeselectItem(movedIndex, false);
				selectionDelegate.ItemDeselected(platform, movedIndex);
				await DrainTap();

				Assert.Empty(collectionView.SelectedItems);
				Assert.Equal(2, taps.Count);
				Assert.Same(displayedItem, taps[1].Item);
				Assert.Same(group, taps[1].Group);
				Assert.Equal(3, taps[1].ItemIndex);

				static Task DrainTap()
				{
					var drained = new TaskCompletionSource();
					CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => drained.SetResult());
					return drained.Task;
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ItemTappedDoesNotFireWhenSelectionDisconnectsHandler(bool useItems2)
		{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (useItems2)
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				else
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "A" },
				SelectionMode = SelectionMode.Single
			};
			var taps = new List<object>();
			collectionView.ItemTapped += (_, e) => taps.Add(e.Item);

			await CreateHandlerAndAddToWindow(collectionView, async () =>
			{
				var handler = collectionView.Handler;
				var platform = useItems2
					? ((CollectionViewHandler2)handler).Controller.CollectionView
					: ((CollectionViewHandler)handler).Controller.CollectionView;
#pragma warning restore CS0618
				var selectionDelegate = (UICollectionViewDelegate)platform.Delegate;
				collectionView.SelectionChanged += (_, _) => handler.DisconnectHandler();
				using var a = NSIndexPath.FromItemSection(0, 0);
				Assert.True(selectionDelegate.ShouldSelectItem(platform, a));
				selectionDelegate.ItemSelected(platform, a);
				Assert.Null(handler.PlatformView);

				var drained = new TaskCompletionSource();
				CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => drained.SetResult());
				await drained.Task;
				Assert.Empty(taps);
			});
		}

		[Fact]
		public async Task ChangingSelectionModeToNoneClearsButtonTraitFromNestedAccessibilityElement()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					handlers.AddHandler<Grid, LayoutHandler>();
					handlers.AddHandler<Border, BorderHandler>();
					handlers.AddHandler<Label, LabelHandler>();
					handlers.AddHandler<CheckBox, CheckBoxHandler>();
				});
			});

			Grid taskAccessibilityElement = null;
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Survey Employees" },
				SelectionMode = SelectionMode.Single,
				ItemTemplate = new DataTemplate(() =>
				{
					taskAccessibilityElement = new Grid();
					SemanticProperties.SetDescription(taskAccessibilityElement, "Survey Employees");
					taskAccessibilityElement.Add(new Label { Text = "Survey Employees" });

					var content = new Grid();
					content.Add(taskAccessibilityElement);
					content.Add(new CheckBox());

					return new Border { Content = content };
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertHelpers.AssertEventually(() =>
					taskAccessibilityElement?.Handler?.PlatformView is MauiView platformView &&
					(platformView.AccessibilityTraits & UIAccessibilityTrait.Button) == UIAccessibilityTrait.Button,
					message: "The nested accessibility element was not assigned the Button trait.");

				// Sanity check: the trait was applied while the item was selectable.
				var platformAccessibilityElement = Assert.IsAssignableFrom<MauiView>(taskAccessibilityElement?.Handler?.PlatformView);

				Assert.Equal(UIAccessibilityTrait.Button,
					platformAccessibilityElement.AccessibilityTraits & UIAccessibilityTrait.Button);

				// Switching to SelectionMode.None should clear the previously-applied trait
				// from that exact tracked descendant, without needing a full rebind.
				collectionView.SelectionMode = SelectionMode.None;

				await AssertHelpers.AssertEventually(() =>
					(platformAccessibilityElement.AccessibilityTraits & UIAccessibilityTrait.Button) == 0,
					message: "The Button trait was not cleared after selection was disabled.");

				Assert.Equal((UIAccessibilityTrait)0,
					platformAccessibilityElement.AccessibilityTraits & UIAccessibilityTrait.Button);
			});
		}

		[Fact]
		public async Task ChangingAccessibilityTargetClearsButtonTraitFromPreviouslyTargetedElement()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					handlers.AddHandler<Grid, LayoutHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			Grid taskAccessibilityElement = null;
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Survey Employees" },
				SelectionMode = SelectionMode.Single,
				ItemTemplate = new DataTemplate(() =>
				{
					taskAccessibilityElement = new Grid();
					SemanticProperties.SetDescription(taskAccessibilityElement, "Survey Employees");
					taskAccessibilityElement.Add(new Label { Text = "Survey Employees" });

					return taskAccessibilityElement;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertHelpers.AssertEventually(() =>
					taskAccessibilityElement?.Handler?.PlatformView is MauiView platformView &&
					platformView.IsAccessibilityElement &&
					(platformView.AccessibilityTraits & UIAccessibilityTrait.Button) == UIAccessibilityTrait.Button,
					message: "The initial accessibility target was not assigned the Button trait.");

				var platformAccessibilityElement = Assert.IsAssignableFrom<MauiView>(taskAccessibilityElement?.Handler?.PlatformView);
				Assert.True(platformAccessibilityElement.IsAccessibilityElement);
				Assert.Equal(UIAccessibilityTrait.Button,
					platformAccessibilityElement.AccessibilityTraits & UIAccessibilityTrait.Button);

				// Demote the layout so target discovery moves to its child label, then clear
				// selection before promoting the original layout again.
				SemanticProperties.SetDescription(taskAccessibilityElement, null);
				Assert.False(platformAccessibilityElement.IsAccessibilityElement);

				collectionView.SelectionMode = SelectionMode.None;
				SemanticProperties.SetDescription(taskAccessibilityElement, "Survey Employees");

				await AssertHelpers.AssertEventually(() =>
					platformAccessibilityElement.IsAccessibilityElement &&
					(platformAccessibilityElement.AccessibilityTraits & UIAccessibilityTrait.Button) == 0,
					message: "The promoted non-selectable element retained the Button trait.");

				Assert.True(platformAccessibilityElement.IsAccessibilityElement);
				Assert.Equal((UIAccessibilityTrait)0,
					platformAccessibilityElement.AccessibilityTraits & UIAccessibilityTrait.Button);
			});
		}

		[Fact]
		public async Task CollectionViewContentRespectsMargin()
		{
			SetupBuilder();

			// We'll use an EmptyView to assess whether the CollectionView's content 
			// is being properly offset by the margin
			var emptyView = new VerticalStackLayout();
			var emptyViewContent = new Label { Text = "test" };
			emptyView.Add(emptyViewContent);

			double margin = 2;

			var collectionView = new CollectionView
			{
				Margin = new Thickness(margin),
				EmptyView = emptyView,
			};

			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);

				if (emptyViewContent.Handler.PlatformView is not UIView nativeLabel)
				{
					throw new XunitException("EmptyView Content is not a UIView");
				}

				var point = new CGPoint(nativeLabel.Frame.Left, nativeLabel.Frame.Top);

				// Convert the local point to an absolute point in the window 
				var absPoint = nativeLabel.ConvertPointToView(point, null);

				Assert.Equal(margin, absPoint.X);
			});
		}

		//src/Compatibility/Core/tests/iOS/ObservableItemsSourceTests.cs
		[Fact(DisplayName = "IndexPath Range Generation Is Correct")]
		public void GenerateIndexPathRange()
		{
			SetupBuilder();

			var result = IndexPathHelpers.GenerateIndexPathRange(0, 0, 5);

			Assert.Equal(5, result.Length);

			Assert.Equal(0, result[0].Section);
			Assert.Equal(0, (int)result[0].Item);

			Assert.Equal(0, result[4].Section);
			Assert.Equal(4, (int)result[4].Item);
		}

		//src/Compatibility/Core/tests/iOS/ObservableItemsSourceTests.cs
		[Fact(DisplayName = "IndexPath Range Generation For Loops Is Correct")]
		public void GenerateIndexPathRangeForLoop()
		{
			SetupBuilder();

			var result = IndexPathHelpers.GenerateLoopedIndexPathRange(0, 15, 3, 2, 3);

			Assert.Equal(9, result.Length);

			for (int i = 0; i < result.Length; i++)
			{
				Assert.Equal(0, result[i].Section);
			}

			Assert.Equal(2, (int)result[0].Item);
			Assert.Equal(3, (int)result[1].Item);
			Assert.Equal(4, (int)result[2].Item);

			Assert.Equal(7, (int)result[3].Item);
			Assert.Equal(8, (int)result[4].Item);
			Assert.Equal(9, (int)result[5].Item);

			Assert.Equal(12, (int)result[6].Item);
			Assert.Equal(13, (int)result[7].Item);
			Assert.Equal(14, (int)result[8].Item);
		}

		//src/Compatibility/Core/tests/iOS/ObservableItemsSourceTests.cs
		[Fact(DisplayName = "IndexPath Validity Check Is Correct")]
		public void IndexPathValidTest()
		{
			var list = new List<string>
			{
				"one",
				"two",
				"three"
			};

			var source = new ListSource((IEnumerable<object>)list);

			var valid = NSIndexPath.FromItemSection(2, 0);
			var invalidItem = NSIndexPath.FromItemSection(7, 0);
			var invalidSection = NSIndexPath.FromItemSection(1, 9);

			Assert.True(source.IsIndexPathValid(valid));
			Assert.False(source.IsIndexPathValid(invalidItem));
			Assert.False(source.IsIndexPathValid(invalidSection));
		}

		private async Task ClearingItemsSourceAfterCellMeasureInvalidationDoesNotCrashHelper<THandler>()
			where THandler : class, IElementHandler
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, THandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var labels = new List<Label>();
			var items = new ObservableCollection<string>
			{
				"one",
				"two",
				"three",
				"four"
			};

			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				WidthRequest = 300,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label
					{
						LineBreakMode = LineBreakMode.WordWrap
					};

					label.SetBinding(Label.TextProperty, ".");
					labels.Add(label);

					return label;
				})
			};

			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<THandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);

				Assert.NotEmpty(labels);

				// Change text of all the labels to force a relayout, including those that were
				// only used for measurement cell. Now we should be sure that all visible cells
				// have their MeasureInvalidated == true.
				foreach (var label in labels)
					label.Text = label.Text + " with enough extra text to invalidate the measured cell size";
				// Add another item to force an animation
				items.Add("five");
				// Reset the data source to force another animation and a layout pass
				collectionView.ItemsSource = null;

				var platformView = (UIView)handler.PlatformView;
				var uiCollectionView = platformView as UICollectionView ?? platformView.Subviews.OfType<UICollectionView>().FirstOrDefault();
				Assert.NotNull(uiCollectionView);
				// Force synchronous flush of the ItemsSource reloading
				await uiCollectionView.PerformBatchUpdatesAsync(() => { });
				// Force a layout
				platformView.LayoutIfNeeded();
			});
		}

		[Fact(DisplayName = "CollectionView Does Not Crash After Resetting Source With Running Animation")]
		public Task ClearingItemsSourceAfterCellMeasureInvalidationDoesNotCrash()
		{
			return ClearingItemsSourceAfterCellMeasureInvalidationDoesNotCrashHelper<CollectionViewHandler2>();
		}

		[Fact(DisplayName = "CollectionView Does Not Leak With Default ItemsLayout")]
		public async Task CollectionViewDoesNotLeakWithDefaultItemsLayout()
		{
			SetupBuilder();

			WeakReference weakCollectionView = null;
			WeakReference weakHandler = null;

			await InvokeOnMainThreadAsync(async () =>
			{
				var collectionView = new CollectionView
				{
					ItemsSource = new List<string> { "Item 1", "Item 2", "Item 3" },
					ItemTemplate = new DataTemplate(() => new Label())
					// Note: Not setting ItemsLayout - using the default
				};

				weakCollectionView = new WeakReference(collectionView);

				var handler = await CreateHandlerAsync<CollectionViewHandler2>(collectionView);

				// Verify handler is created
				Assert.NotNull(handler);

				// Store weak reference to the handler
				weakHandler = new WeakReference(handler);

				// Disconnect the handler
				((IElementHandler)handler).DisconnectHandler();
			});

			// Force garbage collection
			await AssertionExtensions.WaitForGC(weakCollectionView, weakHandler);

			// Verify the CollectionView was collected
			Assert.False(weakCollectionView.IsAlive, "CollectionView should have been garbage collected");

			// Verify the handler was collected
			Assert.False(weakHandler.IsAlive, "CollectionViewHandler2 should have been garbage collected");
		}

		[Fact(DisplayName = "CollectionView Does Not Leak When Removed From Live Layout")]
		public async Task CollectionViewDoesNotLeakWhenRemovedFromLiveLayout()
		{
			SetupBuilder();

			var items = new ObservableCollection<string> { "Item 1", "Item 2", "Item 3" };
			var itemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical);
			var references = await AddAndRemoveCollectionViews(items, itemsLayout);

			await AssertionExtensions.WaitForGC(references);

			GC.KeepAlive(items);
			GC.KeepAlive(itemsLayout);
		}

		[Fact(DisplayName = "CollectionView Does Not Retain Shared Items Source Observers")]
		public async Task CollectionViewDoesNotRetainSharedItemsSourceObservers()
		{
			SetupBuilder();

			var items = new ObservableCollection<string> { "Item 1", "Item 2", "Item 3" };
			var itemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical);
			var initialSubscriberCount = GetCollectionChangedSubscriberCount(items);
			var references = await AddAndRemoveCollectionViews(items, itemsLayout);

			await AssertionExtensions.WaitForGC(references);

			Assert.Equal(initialSubscriberCount, GetCollectionChangedSubscriberCount(items));
			GC.KeepAlive(items);
			GC.KeepAlive(itemsLayout);
		}

		[Fact(DisplayName = "Grouped CollectionView Does Not Retain Shared Items Source Observers")]
		public async Task GroupedCollectionViewDoesNotRetainSharedItemsSourceObservers()
		{
			SetupBuilder();

			var groups = new ObservableCollection<ObservableCollection<string>>
			{
				new() { "Group 1 Item 1" },
				new() { "Group 2 Item 1" }
			};
			var itemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical);
			var groupSubscriberCount = GetCollectionChangedSubscriberCount(groups);
			var itemSubscriberCounts = groups.Select(GetCollectionChangedSubscriberCount).ToArray();
			var references = await AddAndRemoveCollectionViews(groups, itemsLayout, isGrouped: true);

			await AssertionExtensions.WaitForGC(references);

			Assert.Equal(groupSubscriberCount, GetCollectionChangedSubscriberCount(groups));
			for (int i = 0; i < groups.Count; i++)
			{
				Assert.Equal(itemSubscriberCounts[i], GetCollectionChangedSubscriberCount(groups[i]));
			}

			GC.KeepAlive(groups);
			GC.KeepAlive(itemsLayout);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		async Task<WeakReference[]> AddAndRemoveCollectionViews<T>(
			IEnumerable<T> items,
			IItemsLayout itemsLayout,
			bool isGrouped = false)
		{
			var references = new List<WeakReference>();
			var layout = new VerticalStackLayout();

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				for (int i = 0; i < 20; i++)
				{
					var collectionView = new CollectionView
					{
						IsGrouped = isGrouped,
						ItemsLayout = itemsLayout,
						ItemsSource = items,
						ItemTemplate = new DataTemplate(() => new Label())
					};

					layout.Add(collectionView);
					await Task.Delay(50);

					references.Add(new WeakReference(collectionView));
					references.Add(new WeakReference(collectionView.Handler));
					layout.Remove(collectionView);
				}
			});

			return references.ToArray();
		}

		static int GetCollectionChangedSubscriberCount<T>(ObservableCollection<T> source)
		{
			var field = typeof(ObservableCollection<T>).GetField("CollectionChanged", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(field);
			return (field.GetValue(source) as Delegate)?.GetInvocationList().Length ?? 0;
		}

		/// <summary>
		/// Simulates what a developer might do with a Page/View
		/// </summary>
		class MyUserControl : CollectionView
		{
			public List<WeakReference> Labels { get; set; }

			/// <summary>
			/// Used for reproducing a leak w/ instance methods on ItemsView.ItemTemplate
			/// </summary>
			public object LoadDataTemplate()
			{
				var label = new Label();
				Labels.Add(new(label));
				return label;
			}
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task RemeasuringVisibleItemDoesNotScrollToFirstItem(ItemsLayoutOrientation orientation)
		{
			SetupItemRemeasureBuilder();

			var items = CreateResizableItems();
			var collectionView = CreateResizableItemsCollectionView(items, orientation);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var nativeView = handler.Controller.CollectionView;
				double Offset() => orientation == ItemsLayoutOrientation.Horizontal ? nativeView.ContentOffset.X : nativeView.ContentOffset.Y;

				var cell = await ScrollToResizableItem(collectionView, nativeView, Offset);
				Assert.IsType<TemplatedCell2>(cell);
				items[52].Size = 140;

				await Task.Delay(1000);

				Assert.True(Offset() > 500, $"Expected the scroll position to be kept away from the first item, but the offset was {Offset()}.");
			});
		}

		[Theory]
		[InlineData("Add")]
		[InlineData("Insert")]
		[InlineData("Remove")]
#if !MACCATALYST
		[InlineData("Replace")]
#endif
		public async Task KeepItemsInViewScrollsToFirstItemWhenItemsChange(string change)
		{
			SetupItemRemeasureBuilder();

			var items = CreateResizableItems();
			var collectionView = CreateResizableItemsCollectionView(items, ItemsLayoutOrientation.Vertical);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var nativeView = handler.Controller.CollectionView;
				double Offset() => nativeView.ContentOffset.Y;

				await ScrollToResizableItem(collectionView, nativeView, Offset);

				switch (change)
				{
					case "Add":
						items.Add(new ResizableItem());
						break;
					case "Insert":
						items.Insert(52, new ResizableItem());
						break;
					case "Remove":
						items.RemoveAt(52);
						break;
					case "Replace":
						items[52] = new ResizableItem();
						break;
				}

				await Task.Delay(1000);

				Assert.Contains(nativeView.IndexPathsForVisibleItems, path => path.Item == 0);
			});
		}

		void SetupItemRemeasureBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					RegisterCommonHandlers(handlers);
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				});
			});
		}

		static ObservableCollection<ResizableItem> CreateResizableItems() =>
			new(Enumerable.Range(0, 100).Select(_ => new ResizableItem()));

		static CollectionView CreateResizableItemsCollectionView(ObservableCollection<ResizableItem> items, ItemsLayoutOrientation orientation)
		{
			var isHorizontal = orientation == ItemsLayoutOrientation.Horizontal;
			return new CollectionView
			{
				HeightRequest = 450,
				WidthRequest = 300,
				ItemsLayout = new LinearItemsLayout(orientation),
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label { Text = "Item" };
					label.SetBinding(isHorizontal ? VisualElement.WidthRequestProperty : VisualElement.HeightRequestProperty, nameof(ResizableItem.Size));
					return label;
				})
			};
		}

		static async Task<UICollectionViewCell> ScrollToResizableItem(CollectionView collectionView, UICollectionView nativeView, Func<double> offset)
		{
			await Task.Delay(1000);
			collectionView.ScrollTo(50, position: ScrollToPosition.Start, animate: false);
			await Task.Delay(1500);

			Assert.True(offset() > 1000, $"Expected to start scrolled to the middle of the list, but the offset was {offset()}.");

			var cell = nativeView.CellForItem(NSIndexPath.FromItemSection(52, 0));
			Assert.NotNull(cell);
			return cell;
		}

		class ResizableItem : INotifyPropertyChanged
		{
			double _size = 100;

			public double Size
			{
				get => _size;
				set
				{
					_size = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Size)));
				}
			}

			public event PropertyChangedEventHandler PropertyChanged;
		}

		[Fact]
		public async Task CollectionViewScrollsToTopIsEnabled()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, 20).Select(i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				var uiCollectionView = handler.Controller.CollectionView;
				Assert.True(uiCollectionView.ScrollsToTop, "CollectionView's UICollectionView should have ScrollsToTop enabled");
			});
		}

		Rect GetCollectionViewCellBounds(IView cellContent)
		{
			if (!cellContent.ToPlatform().IsLoaded())
			{
				throw new System.Exception("The cell is not in the visual tree");
			}

			return cellContent.ToPlatform().GetParentOfType<UIKit.UICollectionViewCell>().GetBoundingBox();
		}

		// Regression test for https://github.com/dotnet/maui/issues/34635
		[Fact("CollectionView cell MauiViews should be treated as UIScrollView descendants and not apply safe area independently")]
		[Category(TestCategory.CollectionView)]
		public async Task CollectionViewCellContentShouldBeScrollViewDescendant()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, 5).Select(i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(() =>
				{
					var grid = new Grid { Padding = new Thickness(10) };
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					grid.Add(label);
					return grid;
				}),
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await Task.Delay(500);

				var platformCV = collectionView.ToPlatform();
				Assert.NotNull(platformCV);

				var uiCollectionView = platformCV as UICollectionView
					?? platformCV.GetParentOfType<UICollectionView>();

				if (uiCollectionView is null && platformCV is UIView pv)
					uiCollectionView = pv.Subviews.OfType<UICollectionView>().FirstOrDefault();

				Assert.NotNull(uiCollectionView);

				var visibleCells = uiCollectionView.VisibleCells;
				Assert.NotEmpty(visibleCells);

				foreach (var cell in visibleCells)
				{
					foreach (var mv in FindAllSubviews<MauiView>(cell))
					{
						mv.SetNeedsLayout();
						mv.LayoutIfNeeded();

						Assert.False(mv.AppliesSafeAreaAdjustments,
							$"CollectionView cell MauiView '{mv.View?.GetType().Name}' should not apply safe area adjustments. " +
							"Cell views inside UICollectionView must be treated as scroll view descendants.");
					}
				}
			});
		}

		static List<T> FindAllSubviews<T>(UIView root) where T : UIView
		{
			var result = new List<T>();
			foreach (var subview in root.Subviews)
			{
				if (subview is T match)
					result.Add(match);
				result.AddRange(FindAllSubviews<T>(subview));
			}
			return result;
		}

		[Fact(DisplayName = "CarouselView ScrollBar Visibility should Update")]
		public async Task CheckCarouselViewScrollBarVisibilityUpdates()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, CarouselViewHandler2>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var carouselView = new CarouselView
			{
				ItemsSource = new List<string> { "Item 1", "Item 2", "Item 3", "Item 4", "Item 5" },
				ItemTemplate = new DataTemplate(() => new Label { WidthRequest = 200 })
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carouselView, async handler =>
			{
				await Task.Delay(100); // Allow layout to complete
				var nativeCollectionView = handler.Controller?.CollectionView;
				Assert.NotNull(nativeCollectionView);

				// CarouselView should use CompositionalLayout
				Assert.IsType<UICollectionViewCompositionalLayout>(nativeCollectionView.CollectionViewLayout);

				// Test ScrollBarVisibility.Always
				carouselView.HorizontalScrollBarVisibility = ScrollBarVisibility.Always;
				carouselView.VerticalScrollBarVisibility = ScrollBarVisibility.Always;
				await Task.Delay(100); // Allow BeginInvokeOnMainThread callbacks to drain

				// Poll for the internal scroll view (it may not be created synchronously)
				UIScrollView internalScrollView = null;
				for (int attempt = 0; attempt < 10 && internalScrollView == null; attempt++)
				{
					internalScrollView = FindInternalScrollView(nativeCollectionView);
					if (internalScrollView == null)
						await Task.Delay(100);
				}
				Assert.NotNull(internalScrollView); // Must exist for the test to be valid

				Assert.True(internalScrollView.ShowsHorizontalScrollIndicator);
				Assert.True(internalScrollView.ShowsVerticalScrollIndicator);
				Assert.True(nativeCollectionView.ShowsHorizontalScrollIndicator);
				Assert.True(nativeCollectionView.ShowsVerticalScrollIndicator);

				// Test ScrollBarVisibility.Never
				carouselView.HorizontalScrollBarVisibility = ScrollBarVisibility.Never;
				carouselView.VerticalScrollBarVisibility = ScrollBarVisibility.Never;
				await Task.Delay(100);

				Assert.False(internalScrollView.ShowsHorizontalScrollIndicator); // Key assertion for this bug!
				Assert.False(internalScrollView.ShowsVerticalScrollIndicator);
				Assert.False(nativeCollectionView.ShowsHorizontalScrollIndicator);
				Assert.False(nativeCollectionView.ShowsVerticalScrollIndicator);
			});
		}

		private static UIScrollView FindInternalScrollView(UICollectionView collectionView)
		{
			// In CV2 the scroll indicators are managed by an internal UIScrollView.
			foreach (var subview in collectionView.Subviews)
			{
				if (subview is UIScrollView scrollView && scrollView != collectionView)
				{
					return scrollView;
				}
			}
			return null;
		}

		// Regression test for https://github.com/dotnet/maui/issues/36010
		// CollectionViewHandler2 must not throw NullReferenceException when a
		// GridItemsLayout property changes after the handler has been disconnected
		// and then reconnected (the cached-workspace / native-host restore pattern).
		[Theory(DisplayName = "CollectionViewHandler2 Does Not Crash After Disconnect-Restore-PropertyChange")]
		[InlineData(nameof(GridItemsLayout.Span))]
		[InlineData(nameof(GridItemsLayout.HorizontalItemSpacing))]
		[InlineData(nameof(GridItemsLayout.VerticalItemSpacing))]
		[InlineData(nameof(ItemsLayout.SnapPointsType))]
		[InlineData(nameof(ItemsLayout.SnapPointsAlignment))]
		[Category(TestCategory.CollectionView)]
		public async Task CollectionViewHandler2DoesNotCrashAfterDisconnectRestorePropertyChange(string propertyName)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var itemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical)
			{
				HorizontalItemSpacing = 8,
				VerticalItemSpacing = 8
			};

			var collectionView = new CollectionView
			{
				HeightRequest = 300,
				WidthRequest = 300,
				ItemsLayout = itemsLayout,
				ItemsSource = Enumerable.Range(1, 12).Select(i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await Task.Delay(200);

				// Step 1: Shelve — disconnect the handler (sets _layoutPropertyCache = null)
				var mauiContext = handler.MauiContext;
				((IElementHandler)handler).DisconnectHandler();

				await Task.Delay(50);

				// Step 2: Restore — re-attach the same handler instance
				((IElementHandler)handler).SetMauiContext(mauiContext);
				((IElementHandler)handler).SetVirtualView(collectionView);

				await Task.Delay(50);

				// Step 3: Change a GridItemsLayout property — must NOT throw NullReferenceException.
				// Before the fix, _layoutPropertyCache was null here and TryGetValue crashed.
				var exception = await Record.ExceptionAsync(async () =>
				{
					await InvokeOnMainThreadAsync(() =>
					{
						switch (propertyName)
						{
							case nameof(GridItemsLayout.Span):
								itemsLayout.Span = 4;
								break;
							case nameof(GridItemsLayout.HorizontalItemSpacing):
								itemsLayout.HorizontalItemSpacing = 16;
								break;
							case nameof(GridItemsLayout.VerticalItemSpacing):
								itemsLayout.VerticalItemSpacing = 16;
								break;
							case nameof(ItemsLayout.SnapPointsType):
								itemsLayout.SnapPointsType = SnapPointsType.MandatorySingle;
								break;
							case nameof(ItemsLayout.SnapPointsAlignment):
								itemsLayout.SnapPointsAlignment = SnapPointsAlignment.Center;
								break;
						}
					});
				});

				Assert.Null(exception);
			});
		}

		// Regression test for https://github.com/dotnet/maui/issues/36010 (LinearItemsLayout path)
		// ItemSpacing change on a LinearItemsLayout must also survive disconnect+restore.
		[Fact(DisplayName = "CollectionViewHandler2 Does Not Crash After Disconnect-Restore-LinearItemSpacingChange")]
		[Category(TestCategory.CollectionView)]
		public async Task CollectionViewHandler2DoesNotCrashAfterDisconnectRestoreLinearItemSpacingChange()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var itemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
			{
				ItemSpacing = 4
			};

			var collectionView = new CollectionView
			{
				HeightRequest = 300,
				WidthRequest = 300,
				ItemsLayout = itemsLayout,
				ItemsSource = Enumerable.Range(1, 12).Select(i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await Task.Delay(200);

				var mauiContext = handler.MauiContext;
				((IElementHandler)handler).DisconnectHandler();

				await Task.Delay(50);

				((IElementHandler)handler).SetMauiContext(mauiContext);
				((IElementHandler)handler).SetVirtualView(collectionView);

				await Task.Delay(50);

				var exception = await Record.ExceptionAsync(async () =>
				{
					await InvokeOnMainThreadAsync(() =>
					{
						itemsLayout.ItemSpacing = 20;
					});
				});

				Assert.Null(exception);
			});
		}

		[Fact(DisplayName = "Vertical grid estimates unmeasured items with the measured item height")]
		public async Task VerticalGridEstimatesUnmeasuredItemsWithMeasuredHeight()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				HeightRequest = 500,
				WidthRequest = 300,
				ItemsLayout = new GridItemsLayout(3, ItemsLayoutOrientation.Vertical),
				ItemsSource = Enumerable.Range(1, 300).Select(i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(() => new Grid { HeightRequest = 200 })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var nativeCollectionView = handler.Controller.CollectionView;

				// This item is far from the visible area, so it only has the estimated height
				await AssertEventually(() => nativeCollectionView.CollectionViewLayout
					.LayoutAttributesForItem(NSIndexPath.FromItemSection(299, 0))?.Frame.Height == 200);
			});
		}

		[Fact]
		public async Task VerticalGridRefreshesEstimateWhenVisibleItemsGrow()
		{
			SetupBuilder();

			const double initialHeight = 80;
			const double grownHeight = 200;
			var collectionView = new CollectionView
			{
				HeightRequest = 500,
				WidthRequest = 300,
				ItemsLayout = new GridItemsLayout(3, ItemsLayoutOrientation.Vertical),
				ItemsSource = Enumerable.Range(1, 300).Select(i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(() => new Grid { HeightRequest = initialHeight })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var nativeCollectionView = handler.Controller.CollectionView;
				var layout = nativeCollectionView.CollectionViewLayout;
				using var firstItem = NSIndexPath.FromItemSection(0, 0);
				using var distantItem = NSIndexPath.FromItemSection(299, 0);

				await AssertEventually(() => layout.LayoutAttributesForItem(distantItem)?.Frame.Height == initialHeight,
					message: "The initial item height should become the estimate for unmeasured items.");

				await InvokeOnMainThreadAsync(() =>
				{
					var cell = Assert.IsType<TemplatedCell2>(nativeCollectionView.CellForItem(firstItem));
					var item = Assert.IsType<Grid>(cell.PlatformHandler?.VirtualView);
					item.HeightRequest = grownHeight;
				});

				await AssertEventually(() => nativeCollectionView.CellForItem(firstItem)?.Frame.Height == grownHeight,
					message: "The visible cell must remeasure after growing.");
				await AssertEventually(() => layout.LayoutAttributesForItem(distantItem)?.Frame.Height == grownHeight,
					message: "Growing visible items should refresh the estimate used by unmeasured items.");
			});
		}

		[Fact]
		public async Task VerticalGridShowsAllColumnsWhenScrollingBack()
		{
			SetupBuilder();

			const int span = 3;
			const double itemHeight = 200;
			var items = Enumerable.Range(1, 150).Select(i => $"Item {i}").ToArray();
			var collectionView = new CollectionView
			{
				HeightRequest = 500,
				WidthRequest = 300,
				ItemsLayout = new GridItemsLayout(span, ItemsLayoutOrientation.Vertical),
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label { HeightRequest = itemHeight, VerticalTextAlignment = TextAlignment.Center };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var nativeCollectionView = handler.Controller.CollectionView;
				using var distantItem = NSIndexPath.FromItemSection(120, 0);

				bool ShowsFirstRow()
				{
					var visibleItems = nativeCollectionView.IndexPathsForVisibleItems;
					for (int column = 0; column < span; column++)
					{
						var indexPath = visibleItems.FirstOrDefault(path => path.Section == 0 && path.Item == column);
						if (indexPath is null ||
							nativeCollectionView.CellForItem(indexPath) is not TemplatedCell2 cell ||
							cell.PlatformHandler?.VirtualView is not Label label || label.Text != items[column])
						{
							return false;
						}
					}

					return true;
				}

				await AssertEventually(ShowsFirstRow, message: "All three columns should display before scrolling.");
				var firstItem = nativeCollectionView.IndexPathsForVisibleItems.First(path => path.Section == 0 && path.Item == 0);
				var firstCell = nativeCollectionView.CellForItem(firstItem);
				var returnOffset = new CGPoint((double)nativeCollectionView.ContentOffset.X, (double)firstCell.Frame.Top + itemHeight / 2);

				nativeCollectionView.ScrollToItem(distantItem, UICollectionViewScrollPosition.Top, false);
				await AssertEventually(() => nativeCollectionView.IndexPathsForVisibleItems.Any(path => path.Item >= 120) &&
					!nativeCollectionView.IndexPathsForVisibleItems.Any(path => path.Item < span),
					message: "Scrolling down should move the first row off screen.");

				// Return directly to a partial row, where a 30-point placeholder would be above the viewport.
				nativeCollectionView.SetContentOffset(returnOffset, false);
				await AssertEventually(ShowsFirstRow, message: "All three columns should display their original content after scrolling back.");
			});
		}

		[Fact]
		public async Task VerticalGridDoesNotUseHeaderHeightAsItemEstimate()
		{
			SetupBuilder();

			const double headerHeight = 300;
			const double defaultEstimate = 30;
			const double tallItemHeight = 200;
			var collectionView = new CollectionView
			{
				HeightRequest = 500,
				WidthRequest = 300,
				ItemsLayout = new GridItemsLayout(3, ItemsLayoutOrientation.Vertical),
				ItemsSource = Enumerable.Repeat(20d, 150).Concat(Enumerable.Repeat(tallItemHeight, 150)).ToArray(),
				Header = new Grid { HeightRequest = headerHeight },
				ItemTemplate = new DataTemplate(() =>
				{
					var item = new Grid();
					item.SetBinding(VisualElement.HeightRequestProperty, ".");
					return item;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var nativeCollectionView = handler.Controller.CollectionView;
				var layout = nativeCollectionView.CollectionViewLayout;
				UICollectionViewLayoutAttributes headerAttributes = null;
				await AssertEventually(() =>
				{
					headerAttributes = layout.LayoutAttributesForElementsInRect(nativeCollectionView.Bounds)?
						.FirstOrDefault(attributes => attributes.RepresentedElementCategory == UICollectionElementCategory.SupplementaryView &&
							attributes.Frame.Height == headerHeight);
					return headerAttributes is not null;
				}, message: "The header must be measured before checking the item estimate.");

				// Exercise the supplementary callback even if UIKit doesn't deliver it during this layout pass.
				layout.ShouldInvalidateLayout(headerAttributes, headerAttributes);
				layout.InvalidateLayout();
				nativeCollectionView.LayoutIfNeeded();

				using var distantItem = NSIndexPath.FromItemSection(299, 0);
				// Only short items have been seen, so an incorrectly learned header height cannot be overwritten.
				Assert.Equal(defaultEstimate, (double?)layout.LayoutAttributesForItem(distantItem)?.Frame.Height);

				using var tallItem = NSIndexPath.FromItemSection(180, 0);
				nativeCollectionView.ScrollToItem(tallItem, UICollectionViewScrollPosition.Top, false);
				await AssertEventually(() => layout.LayoutAttributesForItem(distantItem)?.Frame.Height == tallItemHeight,
					message: "The first eligible item measurement should replace the default estimate.");
			});
		}
	}
}
