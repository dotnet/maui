using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Handlers.Items2;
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

		async Task CheckReentrantNativeScrollSupersedesGroupHeaderCorrection(bool duringCorrection, bool fromThreshold = false)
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
							// The hook runs after base.LayoutSubviews. Only the queued correction should
							// still have the controller's layout scope active.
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

					first.Loaded += (_, _) =>
					{
						if (ReferenceEquals(first.BindingContext, groups[targetIndex]))
						{
							mutated = true;
							if (addSibling)
								layout.Children.Add(sibling);
							if (removeFirst)
								layout.Children.Remove(first);
						}
					};
					sibling.Loaded += (_, _) =>
					{
						if (ReferenceEquals(sibling.BindingContext, groups[targetIndex]))
						{
							showedSibling = true;
							sibling.IsVisible = true;
						}
					};
					return layout;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var nativeView = handler.Controller.CollectionView;
				await AssertEventually(() => nativeView.Window is not null && nativeView.Bounds.Height > 0 &&
					nativeView.NumberOfSections() == groups.Length);
				using var headerPath = NSIndexPath.FromItemSection(0, targetIndex);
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
				using var headerPath = NSIndexPath.FromItemSection(0, targetIndex);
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
						Assert.IsAssignableFrom<UICollectionViewDelegateFlowLayout>(nativeView.Delegate).DraggingStarted(nativeView);
						var afterCorrection = new TaskCompletionSource<bool>();
						DispatchQueue.MainQueue.DispatchAsync(() => afterCorrection.SetResult(true));
						await afterCorrection.Task;
						Assert.InRange((double)nativeView.ContentOffset.Y - offsetBeforeCorrection, -1d, 1d);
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

		// The deltas of the first Scrolled event a handler gets are measured from the scroll before, which Scrolled skips
		// the visible items for when nothing listens. Whether an item was visible then still counts: Scrolled reports
		// offsets of 0 while none is.
		[Theory(DisplayName = "Scrolled measures deltas from scrolls nothing listened to")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ScrolledMeasuresDeltasFromScrollsNothingListenedTo(bool onlyHeaderVisible)
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				HeightRequest = 400,
				WidthRequest = 300,
				ItemsSource = Enumerable.Range(0, 100).Select(i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 40 }),
				Header = onlyHeaderVisible ? new BoxView { HeightRequest = 2000 } : null,
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				var nativeView = handler.Controller.CollectionView;
				Assert.True(Assert.IsAssignableFrom<ItemsViewDelegator2<ReorderableItemsView, ReorderableItemsViewController2<ReorderableItemsView>>>(nativeView.Delegate).CanSkipVisibleItems);
				Assert.Equal(onlyHeaderVisible, nativeView.IndexPathsForVisibleItems.Length == 0);

				nativeView.SetContentOffset(new CGPoint(0, 500), false);

				ItemsViewScrolledEventArgs scrolled = null;
				collectionView.Scrolled += (_, e) => scrolled = e;
				nativeView.SetContentOffset(new CGPoint(0, 600), false);

				Assert.NotNull(scrolled);
				Assert.Equal(onlyHeaderVisible ? 0 : 600 + (double)nativeView.ContentInset.Top, scrolled.VerticalOffset, 3);
				Assert.Equal(onlyHeaderVisible ? 0 : 100, scrolled.VerticalDelta, 3);
			});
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
	}
}
