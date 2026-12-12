using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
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
		static UICollectionViewLayoutAttributes GetGlobalSupplementaryAttributes(UICollectionViewLayout layout, NSString kind)
		{
			// Layout-wide boundary elements do not use a section item index path.
			var attributes = layout.LayoutAttributesForElementsInRect(new CGRect(CGPoint.Empty, layout.CollectionViewContentSize));
			return Array.Find(attributes, item => item.RepresentedElementKind == kind);
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, true)]
		[InlineData(false, true, true)]
		[InlineData(true, false, true)]
		[InlineData(true, true, true)]
		public async Task HorizontalEmptyViewWithHeaderFooterRendersInEitherPropertyOrder(bool setLayoutFirst, bool useViewEmptyView, bool useLongText)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
					handlers.AddHandler<Label, LabelHandler>();
					handlers.AddHandler<Grid, LayoutHandler>();
				});
			});

			var collectionView = new CollectionView
			{
				WidthRequest = 320,
				HeightRequest = 240
			};
			var headerText = useLongText ? "CollectionView Header(String)" : "Header";
			var footerText = useLongText ? "CollectionView Footer(String)" : "Footer";
			var emptyText = useLongText ? "No Items Available(Grid View)" : "Empty";
			object emptyView = useViewEmptyView
				? new Grid
				{
					Padding = 10,
					Children = { new Label { Text = emptyText } }
				}
				: emptyText;
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);

				var platformView = handler.Controller.CollectionView;
				var originalInset = platformView.ContentInset;
				Action[] updates = setLayoutFirst
					? new Action[]
					{
						() => collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal),
						() => collectionView.Header = headerText,
						() => collectionView.Footer = footerText,
						() => collectionView.EmptyView = emptyView
					}
					: new Action[]
					{
						() => collectionView.EmptyView = emptyView,
						() => collectionView.Footer = footerText,
						() => collectionView.Header = headerText,
						() => collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal)
					};

				foreach (var update in updates)
				{
					update();
					platformView.SetNeedsLayout();
					platformView.LayoutIfNeeded();
				}

				var layout = platformView.CollectionViewLayout;
				UICollectionViewLayoutAttributes GetSupplementaryAttributes(NSString kind)
				{
					var attributes = layout.LayoutAttributesForElementsInRect(new CGRect(CGPoint.Empty, layout.CollectionViewContentSize));
					return Array.Find(attributes, item => item.RepresentedElementKind == kind);
				}

				await AssertEventually(() =>
				{
					var header = GetSupplementaryAttributes(UICollectionElementKindSectionKey.Header);
					var footer = GetSupplementaryAttributes(UICollectionElementKindSectionKey.Footer);
					var empty = platformView.ViewWithTag(ItemsViewController2<ReorderableItemsView>.EmptyTag);

					return header is not null && header.Frame.Width > 0
						&& footer is not null && footer.Frame.Width > 0
						&& empty is not null && !empty.Hidden && empty.Frame.Width > 0 && empty.Frame.Height > 0
						&& header.Frame.Right <= empty.Frame.X + 1
						&& Math.Abs((double)(footer.Frame.X - empty.Frame.Right)) <= 1
						&& platformView.ContentSize.Width >= footer.Frame.Right - 1;
				}, message: "Horizontal CollectionView should reserve scrollable space for its EmptyView in either property order.");

				await AssertEventually(() =>
				{
					// Scrolling can replace UIKit's estimated footer width and change the end offset.
					var endOffset = Math.Max(0, (double)(platformView.ContentSize.Width - platformView.Bounds.Width));
					platformView.SetContentOffset(new CGPoint(endOffset, 0), false);
					platformView.LayoutIfNeeded();

					var header = GetSupplementaryAttributes(UICollectionElementKindSectionKey.Header);
					var footer = Array.Find(platformView.GetVisibleSupplementaryViews(UICollectionElementKindSectionKey.Footer),
						view => !view.Hidden && view.Tag == StructuredItemsViewController2<ReorderableItemsView>.FooterTag);
					var empty = platformView.ViewWithTag(ItemsViewController2<ReorderableItemsView>.EmptyTag);
					return header is not null && footer is not null && empty is not null
						&& !empty.Hidden && empty.Frame.Width > 0 && empty.Frame.Height > 0
						&& header.Frame.Right <= empty.Frame.X + 1
						&& footer.Frame.IntersectsWith(platformView.Bounds)
						&& footer.Frame.Right <= platformView.Bounds.Right + 1
						&& Math.Abs((double)(footer.Frame.X - empty.Frame.Right)) <= 1
						&& platformView.ContentSize.Width >= footer.Frame.Right - 1
						&& (!useLongText || (header.Frame.Width + footer.Frame.Width > platformView.Bounds.Width
							&& platformView.ContentSize.Width > platformView.Bounds.Width));
				}, message: "The footer's trailing edge should be reachable after scrolling to the end.");

				Assert.Equal(originalInset, platformView.ContentInset);
				var emptyFrame = platformView.ViewWithTag(ItemsViewController2<ReorderableItemsView>.EmptyTag).Frame;
				var contentWidth = platformView.ContentSize.Width;

				platformView.SetContentOffset(CGPoint.Empty, false);
				collectionView.EmptyView = null;
				platformView.SetNeedsLayout();
				platformView.LayoutIfNeeded();

				await AssertEventually(() =>
				{
					var footer = GetSupplementaryAttributes(UICollectionElementKindSectionKey.Footer);
					return platformView.ViewWithTag(ItemsViewController2<ReorderableItemsView>.EmptyTag) is null
						&& footer is not null && footer.Frame.X < emptyFrame.Right - 1
						&& platformView.ContentSize.Width < contentWidth - 1;
				}, message: "Clearing EmptyView should remove its reserved space.");
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HorizontalEmptyViewPreMountMeasurementUsesAvailableHeight(bool useMaximumHeight)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView
				{
					ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal),
					EmptyView = new Label { Text = "Empty", WidthRequest = 200, HeightRequest = 100 }
				};
				if (useMaximumHeight)
				{
					collectionView.MaximumHeightRequest = 240;
				}

				var handler = new CollectionViewHandler2();
				handler.SetMauiContext(MauiContext);
				collectionView.Handler = handler;
				try
				{
					var platformView = handler.Controller.CollectionView;
					Assert.Null(platformView.Window);
					var originalFrame = platformView.Frame;
					Assert.Equal(0, (double)platformView.Bounds.Height);
					Assert.True(handler.Controller.GetSize().Width > 0);

					if (useMaximumHeight)
					{
						Assert.Equal(240, handler.GetDesiredSize(320, double.PositiveInfinity).Height, 1);
						Assert.Equal(originalFrame, platformView.Frame);
					}
					else
					{
						Assert.Equal(0, handler.GetDesiredSize(320, double.PositiveInfinity).Height);
						Assert.Equal(originalFrame, platformView.Frame);

						Assert.Equal(240, handler.GetDesiredSize(320, 240).Height, 1);
						Assert.Equal(originalFrame, platformView.Frame);

						Assert.Equal(320, handler.GetDesiredSize(320, 320).Height, 1);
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
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task CollectionViewControllerContainmentRespectsOwnership(bool parentedByHost, bool disconnectWhileMounted)
		{
			Assert.SkipWhen(OperatingSystem.IsMacCatalyst() || !OperatingSystem.IsIOSVersionAtLeast(26),
				"CollectionView controller containment is enabled only on iOS 26 and later.");

			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(RegisterCommonHandlers));

			await CreateHandlerAndAddToWindow<PageHandler>(new ContentPage { Content = new Grid() }, pageHandler =>
			{
				var host = pageHandler.ViewController;
				var collectionView = new CollectionView();
				var handler = CreateHandler<CollectionViewHandler2>(collectionView);
				var controller = handler.Controller;
				var nativeView = handler.PlatformView;

				try
				{
					Assert.Null(nativeView.Window);
					Assert.Null(controller.ParentViewController);

					if (parentedByHost)
						host.AddChildViewController(controller);

					host.View.AddSubview(nativeView);
					if (parentedByHost)
						controller.DidMoveToParentViewController(host);

					Assert.NotNull(nativeView.Window);
					Assert.Same(host, controller.ParentViewController);

					// Disconnect before window removal so that removal cannot mask a disconnect regression.
					if (disconnectWhileMounted)
						((IElementHandler)handler).DisconnectHandler();
					else
					{
						nativeView.RemoveFromSuperview();
						Assert.Null(nativeView.Window);
					}

					Assert.Same(parentedByHost ? host : null, controller.ParentViewController);

					if (disconnectWhileMounted && !parentedByHost)
					{
						nativeView.RemoveFromSuperview();
						Assert.Null(nativeView.Window);

						host.View.AddSubview(nativeView);
						Assert.NotNull(nativeView.Window);
						Assert.Null(controller.ParentViewController);

						GC.KeepAlive(collectionView);
					}
				}
				finally
				{
					if (controller.ParentViewController is not null)
						controller.WillMoveToParentViewController(null);

					nativeView.RemoveFromSuperview();

					if (controller.ParentViewController is not null)
						controller.RemoveFromParentViewController();

					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task HorizontalEmptyViewDesiredWidthIncludesHeaderAndFooterAndShrinksWhenCleared()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				handlers.AddHandler<Label, LabelHandler>();
				handlers.AddHandler<Grid, LayoutHandler>();
			}));

			const double headerWidth = 80;
			const double emptyWidth = 200;
			const double footerWidth = 100;
			const double height = 240;
			var collectionView = new CollectionView
			{
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal),
				Header = new Label { Text = "Header", WidthRequest = headerWidth },
				EmptyView = new Label { Text = "Empty", WidthRequest = emptyWidth },
				Footer = new Label { Text = "Footer", WidthRequest = footerWidth }
			};
			var container = new Grid
			{
				WidthRequest = 320,
				HeightRequest = height,
				Children = { collectionView }
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(container, async _ =>
			{
				var handler = Assert.IsType<CollectionViewHandler2>(collectionView.Handler);
				var platformView = handler.Controller.CollectionView;

				await AssertEventually(() =>
				{
					var header = GetGlobalSupplementaryAttributes(platformView.CollectionViewLayout, UICollectionElementKindSectionKey.Header);
					return header is not null && Math.Abs((double)header.Frame.Width - headerWidth) < 1;
				}, message: "The header should self-size before measuring the horizontal CollectionView.");

				await AssertEventually(() =>
				{
					var endOffset = Math.Max(0, (double)(platformView.ContentSize.Width - platformView.Bounds.Width));
					platformView.SetContentOffset(new CGPoint(endOffset, 0), false);
					platformView.LayoutIfNeeded();

					var layout = platformView.CollectionViewLayout;
					var header = GetGlobalSupplementaryAttributes(layout, UICollectionElementKindSectionKey.Header);
					var footer = GetGlobalSupplementaryAttributes(layout, UICollectionElementKindSectionKey.Footer);
					var empty = platformView.ViewWithTag(ItemsViewController2<ReorderableItemsView>.EmptyTag);
					var desiredSize = handler.GetDesiredSize(double.PositiveInfinity, height);

					return header is not null && footer is not null && empty is not null
						&& Math.Abs((double)header.Frame.Width - headerWidth) < 1
						&& Math.Abs((double)footer.Frame.Width - footerWidth) < 1
						&& Math.Abs((double)empty.Frame.Width - emptyWidth) < 1
						&& Math.Abs(desiredSize.Width - (headerWidth + emptyWidth + footerWidth)) < 1;
				}, message: "Without WidthRequest, the measured width should include the header, EmptyView, and footer.");

				platformView.SetContentOffset(CGPoint.Empty, false);
				collectionView.EmptyView = null;
				platformView.SetNeedsLayout();
				platformView.LayoutIfNeeded();

				await AssertEventually(() =>
				{
					var desiredSize = handler.GetDesiredSize(double.PositiveInfinity, height);
					return platformView.ViewWithTag(ItemsViewController2<ReorderableItemsView>.EmptyTag) is null
						&& Math.Abs(desiredSize.Width - (headerWidth + footerWidth)) < 1;
				}, message: "Clearing EmptyView should shrink the measured width to the header and footer.");
			});
		}

		[Theory]
		[InlineData(FlowDirection.LeftToRight)]
		[InlineData(FlowDirection.RightToLeft)]
		public async Task HorizontalEmptyViewTemplateReservesRequestedWidth(FlowDirection flowDirection)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				handlers.AddHandler<Label, LabelHandler>();
			}));

			const double emptyWidth = 200;
			const double supplementaryWidth = 200;
			const double collectionOffset = 60;
			Label realizedTemplate = null;
			var collectionView = new CollectionView
			{
				FlowDirection = flowDirection,
				WidthRequest = 320,
				HeightRequest = 240,
				ItemsSource = Array.Empty<string>(),
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal),
				Header = new Label { Text = "Header", WidthRequest = supplementaryWidth },
				Footer = new Label { Text = "Footer", WidthRequest = supplementaryWidth },
				EmptyView = "Empty",
				EmptyViewTemplate = new DataTemplate(() => realizedTemplate = new Label
				{
					Text = "Empty",
					WidthRequest = emptyWidth
				})
			};
			var initialFrame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await WaitForUIUpdate(initialFrame, collectionView);
				var controller = handler.Controller;
				var platformView = controller.CollectionView;
				var expectedDirection = flowDirection == FlowDirection.RightToLeft
					? UIUserInterfaceLayoutDirection.RightToLeft
					: UIUserInterfaceLayoutDirection.LeftToRight;
				Assert.Equal(expectedDirection, platformView.EffectiveUserInterfaceLayoutDirection);

				CGRect? GetTemplateFrame()
				{
					var empty = platformView.ViewWithTag(ItemsViewController2<ReorderableItemsView>.EmptyTag);
					return empty is { Hidden: false } && empty.Superview == platformView
						&& ReferenceEquals(empty, realizedTemplate?.Handler?.PlatformView)
						? empty.ConvertRectToView(empty.Bounds, platformView)
						: null;
				}

				await AssertEventually(() =>
				{
					platformView.LayoutIfNeeded();
					return GetTemplateFrame().HasValue;
				}, message: "The EmptyViewTemplate root should be attached directly.");

				double GetEdgeOffset(bool atEnd)
				{
					var inset = platformView.AdjustedContentInset;
					var start = -(double)inset.Left;
					return atEnd
						? Math.Max(start, (double)(platformView.ContentSize.Width - platformView.Bounds.Width + inset.Right))
						: start;
				}

				bool IsSupplementaryVisible(NSString kind) =>
					Array.Exists(platformView.GetVisibleSupplementaryViews(kind), view => !view.Hidden
						&& view.ConvertRectToView(view.Bounds, platformView).IntersectsWith(platformView.Bounds));

				void ScrollToEdge(bool atEnd)
				{
					platformView.SetContentOffset(new CGPoint(GetEdgeOffset(atEnd), -platformView.AdjustedContentInset.Top), false);
					platformView.SetNeedsLayout();
					platformView.LayoutIfNeeded();
				}

				var headerKind = UICollectionElementKindSectionKey.Header;
				var footerKind = UICollectionElementKindSectionKey.Footer;
				bool headerAtEnd = false;
				await AssertEventually(() =>
				{
					platformView.LayoutIfNeeded();
					var layout = platformView.CollectionViewLayout;
					var header = GetGlobalSupplementaryAttributes(layout, headerKind);
					if (header is null)
						return false;

					// Choose the native endpoint from the layout's header position, not MAUI flow direction.
					var midpoint = (GetEdgeOffset(atEnd: false) + GetEdgeOffset(atEnd: true) + (double)platformView.Bounds.Width) / 2;
					headerAtEnd = (double)header.Frame.GetMidX() > midpoint;
					ScrollToEdge(atEnd: headerAtEnd);

					header = GetGlobalSupplementaryAttributes(layout, headerKind);
					return IsSupplementaryVisible(headerKind)
						&& header is not null && Math.Abs((double)header.Frame.Width - supplementaryWidth) < 1;
				}, message: "The header should self-size at its native scroll edge.");

				bool TemplateFollowsHeader(UICollectionViewLayoutAttributes header, CGRect frame) =>
					header is not null && Math.Abs((double)header.Frame.Width - supplementaryWidth) < 1
					&& frame.Height > 0 && Math.Abs((double)frame.Width - emptyWidth) < 1
					&& Math.Abs((double)(frame.X - header.Frame.Right)) < 1
					&& Math.Abs((double)frame.Y) < 1;

				bool AtCollectionOffset(Func<bool> checkGeometry)
				{
					// Set the native origin used by EmptyView layout, not the outer MAUI layout's padding.
					var originalFrame = platformView.Frame;
					try
					{
						platformView.Frame = new CGRect(originalFrame.X, collectionOffset, originalFrame.Width, originalFrame.Height);
						return checkGeometry() && Math.Abs((double)platformView.Frame.Y - collectionOffset) < 1;
					}
					finally
					{
						platformView.Frame = originalFrame;
						controller.LayoutEmptyView();
					}
				}

				await AssertEventually(() => AtCollectionOffset(() =>
				{
					platformView.LayoutIfNeeded();
					controller.LayoutEmptyView();

					var header = GetGlobalSupplementaryAttributes(platformView.CollectionViewLayout, headerKind);
					return GetTemplateFrame() is CGRect frame && TemplateFollowsHeader(header, frame);
				}), message: "In an offset collection the direct template should start after the sized header at collection-local Y=0.");

				await AssertEventually(() => AtCollectionOffset(() =>
				{
					// Bring the footer onscreen so UIKit replaces its estimated width.
					ScrollToEdge(atEnd: !headerAtEnd);
					controller.LayoutEmptyView();
					platformView.LayoutIfNeeded();

					var layout = platformView.CollectionViewLayout;
					var header = GetGlobalSupplementaryAttributes(layout, headerKind);
					var footer = GetGlobalSupplementaryAttributes(layout, footerKind);

					return GetTemplateFrame() is CGRect frame && TemplateFollowsHeader(header, frame)
						&& footer is not null
						&& Math.Abs((double)footer.Frame.Width - supplementaryWidth) < 1
						&& header.Frame.Width + footer.Frame.Width >= platformView.Bounds.Width
						&& GetEdgeOffset(atEnd: true) - GetEdgeOffset(atEnd: false) > 1
						&& Math.Abs((double)platformView.ContentOffset.X - GetEdgeOffset(atEnd: !headerAtEnd)) < 1
						&& IsSupplementaryVisible(footerKind)
						&& Math.Abs((double)(footer.Frame.X - frame.Right)) < 1
						&& platformView.ContentSize.Width >= footer.Frame.Right - 1;
				}), message: "Horizontal EmptyView should reserve the template root's requested width even without free viewport space.");
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HorizontalEmptyViewSnappingBypassRequiresOptInAndReservedWidth(bool useVisibleEmptyView)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				handlers.AddHandler<Label, LabelHandler>();
				handlers.AddHandler<Grid, LayoutHandler>();
			}));

			var headerWidth = useVisibleEmptyView ? 110 : 400;
			const double offsetInsideElement = 20;
			const double subpixelWidth = 0.25;
			var items = new ObservableCollection<string>();
			View emptyView = useVisibleEmptyView
				? new Label { Text = "Empty", WidthRequest = 180 }
				: new Grid { WidthRequest = subpixelWidth, HeightRequest = 0 };
			var collectionView = new CollectionView
			{
				WidthRequest = 180,
				HeightRequest = 180,
				ItemsSource = items,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal)
				{
					SnapPointsType = SnapPointsType.Mandatory,
					SnapPointsAlignment = SnapPointsAlignment.Start
				},
				Header = new Label { Text = "Header", WidthRequest = headerWidth },
				EmptyView = emptyView,
				ItemTemplate = new DataTemplate(() => new Label { Text = "Item", WidthRequest = 260 })
			};
			var initialFrame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await WaitForUIUpdate(initialFrame, collectionView);
				var platformView = handler.Controller.CollectionView;
				var layout = platformView.CollectionViewLayout;
				var emptyOffset = CGPoint.Empty;
				await AssertEventually(() =>
				{
					var header = GetGlobalSupplementaryAttributes(layout, UICollectionElementKindSectionKey.Header);
					var empty = platformView.ViewWithTag(ItemsViewController2<ReorderableItemsView>.EmptyTag);
					if (header is null || empty is null || Math.Abs((double)empty.Frame.Width - emptyView.WidthRequest) >= 0.01)
						return false;

					// The header is the only native layout attribute in this viewport, so Mandatory would snap to it.
					emptyOffset = new CGPoint(header.Frame.X + offsetInsideElement, 0);
					if (Math.Abs((double)header.Frame.Width - headerWidth) >= 1
						|| platformView.ContentSize.Width <= emptyOffset.X + platformView.Bounds.Width)
						return false;

					var attributes = layout.LayoutAttributesForElementsInRect(new CGRect(emptyOffset, platformView.Bounds.Size));
					return attributes.Length == 1 && attributes[0].RepresentedElementKind == UICollectionElementKindSectionKey.Header;
				});
				const string switchName = LayoutFactory2.CustomUICollectionViewCompositionalLayout.DisableHorizontalEmptyViewSnappingSwitch;
				var velocity = new CGPoint(1, 0);
				var headerStart = (double)(emptyOffset.X - offsetInsideElement);

				if (!AppContext.TryGetSwitch(switchName, out _))
				{
					Assert.Equal(headerStart, (double)layout.TargetContentOffset(emptyOffset, velocity).X, 0.01);
				}

				CGPoint GetTargetOffset(CGPoint proposed, bool disableSnapping)
				{
					AppContext.TryGetSwitch(switchName, out var previous);
					try
					{
						AppContext.SetSwitch(switchName, disableSnapping);
						return layout.TargetContentOffset(proposed, velocity);
					}
					finally
					{
						AppContext.SetSwitch(switchName, previous);
					}
				}

				Assert.Equal(headerStart, (double)GetTargetOffset(emptyOffset, disableSnapping: false).X, 0.01);
				Assert.Equal(emptyOffset, GetTargetOffset(emptyOffset, disableSnapping: true));

				if (!useVisibleEmptyView)
				{
					emptyView.WidthRequest = 0;
					handler.Controller.LayoutEmptyView();
					await AssertEventually(() =>
						platformView.ViewWithTag(ItemsViewController2<ReorderableItemsView>.EmptyTag) is { } empty && empty.Frame.Width == 0
						&& Math.Abs((double)GetTargetOffset(emptyOffset, disableSnapping: true).X - headerStart) < 1,
						message: "Shrinking the EmptyView from a subpixel reservation to zero should restore header snapping.");
					return;
				}

				items.Add("Item");
				var itemIndexPath = NSIndexPath.FromItemSection(0, 0);
				await AssertEventually(() =>
				{
					if (platformView.NumberOfItemsInSection(0) != 1
						|| platformView.ViewWithTag(ItemsViewController2<ReorderableItemsView>.EmptyTag) is not null
						|| layout.LayoutAttributesForItem(itemIndexPath) is not { } item)
						return false;

					var proposed = new CGPoint(item.Frame.X + offsetInsideElement, 0);
					return item.Frame.Width > offsetInsideElement + platformView.Bounds.Width
						&& platformView.ContentSize.Width > proposed.X + platformView.Bounds.Width
						&& Math.Abs((double)(GetTargetOffset(proposed, disableSnapping: true).X - item.Frame.X)) < 1;
				}, message: "Mandatory snapping should align to the item after the EmptyView detaches.");
				Assert.Same(layout, platformView.CollectionViewLayout);
			});
		}

		[Fact]
		public async Task HorizontalGroupedEmptyViewWithNoGroupsPreservesExistingSlot()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				WidthRequest = 320,
				HeightRequest = 240,
				IsGrouped = true,
				ItemsSource = Array.Empty<ObservableCollection<string>>(),
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal),
				Header = new Label { Text = "Header", WidthRequest = 80 },
				Footer = new Label { Text = "Footer", WidthRequest = 100 }
			};
			var initialFrame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await WaitForUIUpdate(initialFrame, collectionView);
				var controller = handler.Controller;
				var platformView = controller.CollectionView;
				var layout = Assert.IsType<LayoutFactory2.CustomUICollectionViewCompositionalLayout>(platformView.CollectionViewLayout);
				await AssertEventually(() => platformView.Bounds.Width > 0 && platformView.Bounds.Height > 0);
				Assert.Equal(0, (int)platformView.NumberOfSections());
				platformView.LayoutIfNeeded();

				var originalWidth = layout.CollectionViewContentSize.Width;
				var originalHeader = GetGlobalSupplementaryAttributes(layout, UICollectionElementKindSectionKey.Header);
				Assert.NotNull(originalHeader);
				var originalHeaderFrame = originalHeader.Frame;
				var originalFooterFrame = GetGlobalSupplementaryAttributes(layout, UICollectionElementKindSectionKey.Footer)?.Frame;
				collectionView.EmptyView = new Label { Text = "Empty", WidthRequest = 500 };
				await AssertEventually(() => platformView.ViewWithTag(ItemsViewController2<ReorderableItemsView>.EmptyTag) is not null);
				var slot = controller.LayoutEmptyView();
				platformView.LayoutIfNeeded();
				var empty = platformView.ViewWithTag(ItemsViewController2<ReorderableItemsView>.EmptyTag);

				Assert.NotNull(empty);
				Assert.Equal(0, (int)platformView.NumberOfSections());
				var header = GetGlobalSupplementaryAttributes(layout, UICollectionElementKindSectionKey.Header);
				Assert.NotNull(header);
				Assert.Equal(originalHeaderFrame, header.Frame);
				Assert.Equal(originalFooterFrame, GetGlobalSupplementaryAttributes(layout, UICollectionElementKindSectionKey.Footer)?.Frame);
				var headerHeight = platformView.ViewWithTag(StructuredItemsViewController2<ReorderableItemsView>.HeaderTag)?.Frame.Height ?? 0;
				var footerHeight = platformView.ViewWithTag(StructuredItemsViewController2<ReorderableItemsView>.FooterTag)?.Frame.Height ?? 0;
				Assert.Equal(platformView.Frame.X, slot.X, 1);
				Assert.Equal(platformView.Frame.Y + headerHeight, slot.Y, 1);
				Assert.Equal(platformView.Frame.Width, slot.Width, 1);
				Assert.Equal(Math.Abs(platformView.Frame.Height - headerHeight - footerHeight), slot.Height, 1);
				Assert.Equal(slot.X, empty.Frame.X, 1);
				Assert.Equal(slot.Y, empty.Frame.Y, 1);
				Assert.Equal(slot.Width, empty.Frame.Width, 1);
				Assert.Equal(slot.Height, empty.Frame.Height, 1);
				Assert.Equal(originalWidth, layout.CollectionViewContentSize.Width, 1);
				Assert.False(layout.IsEmptyViewAttached);
			});
		}

		[Fact]
		public async Task EmptyViewIsVisibleAfterResettingHeaderFooterAndLayout()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				SetupShellHandlers(handlers);
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler2>();
			}));

			var collectionView = new CollectionView
			{
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 12 }
			};
			var collectionPage = new ContentPage
			{
				Content = new Grid { Children = { collectionView } }
			};
			var shell = await InvokeOnMainThreadAsync(() => new Shell
			{
				Items = { new ShellContent { Content = collectionPage } }
			});
			const string optionsRoute = "Issue41055Options";
			Routing.RegisterRoute(optionsRoute, typeof(ContentPage));

			try
			{
				await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async _ =>
				{
					await OnLoadedAsync(collectionPage);
					await AssertEventually(() =>
						collectionView.Handler is CollectionViewHandler2 handler &&
						handler.Controller.CollectionView.Window is not null &&
						handler.Controller.CollectionView.Bounds.Width > 0 &&
						handler.Controller.CollectionView.Bounds.Height > 0,
						message: "The CollectionView should be displayed before opening the options page.");

					await shell.GoToAsync(optionsRoute);
					collectionView.Header = "CollectionView Header(String)";
					await Task.Yield();
					collectionView.Footer = "CollectionView Footer(String)";
					await Task.Yield();
					var initialEmptyView = new Grid
					{
						Background = Colors.LightGray,
						Padding = 10,
						Children = { new Label { Text = "No Items Available(Grid View)", TextColor = Colors.Blue, VerticalOptions = LayoutOptions.Center } }
					};
					collectionView.EmptyView = initialEmptyView;
					await Task.Yield();
					collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal) { ItemSpacing = 12 };

					await shell.GoToAsync("..");
					Assert.Same(collectionPage, shell.CurrentPage);
					await AssertEventually(() =>
						collectionView.Handler is CollectionViewHandler2 handler &&
						handler.Controller.CollectionView.Window is not null &&
						handler.Controller.CollectionView.Bounds.Width > 0 &&
						handler.Controller.CollectionView.Bounds.Height > 0 &&
						initialEmptyView.Handler?.PlatformView is UIView { Window: not null },
						message: "The initial EmptyView should be attached before resetting the CollectionView.");

					await shell.GoToAsync(optionsRoute);
					collectionView.Header = null;
					collectionView.Footer = null;
					collectionView.EmptyView = null;
					collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 12 };
					await Task.Yield();

					var emptyLabel = new Label
					{
						Text = "No Items Available(Grid View)",
						TextColor = Colors.Blue,
						VerticalOptions = LayoutOptions.Center
					};
					collectionView.EmptyView = new Grid { Background = Colors.LightGray, Padding = 10, Children = { emptyLabel } };

					await shell.GoToAsync("..");
					Assert.Same(collectionPage, shell.CurrentPage);
					await AssertEventually(() =>
					{
						if (collectionView.Handler is not CollectionViewHandler2 handler ||
							emptyLabel.Handler?.PlatformView is not UIView nativeLabel)
							return false;

						var nativeCollection = handler.Controller.CollectionView;
						if (nativeCollection.Window is null || nativeLabel.Window != nativeCollection.Window ||
							nativeLabel.Bounds.Width <= 0 || nativeLabel.Bounds.Height <= 0)
							return false;

						var labelCenter = new CGPoint(
							nativeLabel.Bounds.X + nativeLabel.Bounds.Width / 2,
							nativeLabel.Bounds.Y + nativeLabel.Bounds.Height / 2);
						var inCollection = false;
						for (UIView ancestor = nativeLabel; ancestor is not null; ancestor = ancestor.Superview)
						{
							if (ancestor.Hidden || ancestor.Alpha <= 0)
								return false;
							if (ancestor == nativeCollection)
								inCollection = true;
							if (ancestor.ClipsToBounds)
							{
								var point = nativeLabel.ConvertPointToView(labelCenter, ancestor);
								var clip = ancestor.Bounds;
								if (point.X < clip.X || point.X >= clip.X + clip.Width ||
									point.Y < clip.Y || point.Y >= clip.Y + clip.Height)
									return false;
							}
						}

						var center = nativeLabel.ConvertPointToView(labelCenter, nativeCollection);
						var bounds = nativeCollection.Bounds;
						return inCollection &&
							center.X >= bounds.X && center.X < bounds.X + bounds.Width &&
							center.Y >= bounds.Y && center.Y < bounds.Y + bounds.Height;
					}, timeout: 3000, message: "The reassigned EmptyView should be visible inside the CollectionView.");
				});
			}
			finally
			{
				Routing.UnRegisterRoute(optionsRoute);
			}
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

		[Theory(DisplayName = "Native CollectionView Does Not Leak After Incremental Inserts and Navigation Pop (Issue 40857)")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeCollectionViewDoesNotLeakAfterIncrementalInsertsAndNavigationPop(bool withHeader)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					RegisterCommonHandlers(handlers);
					handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				});
			});

			var navPage = new NavigationPage(new ContentPage());
			await CreateHandlerAndAddToWindow(new Window(navPage), async () =>
			{
				var nativeReference = await PushCollectionViewAndAddItemsThenPop(navPage, withHeader);
				await AssertionExtensions.WaitForGC(nativeReference);
			});
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static async Task<WeakReference> PushCollectionViewAndAddItemsThenPop(NavigationPage navPage, bool withHeader)
		{
			const int itemCount = 20;
			var items = new ObservableCollection<string>();
			var collectionView = new CollectionView
			{
				Header = withHeader ? new Label { Text = "Header" } : null,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(static () => new Label())
			};

			await navPage.PushAsync(new ContentPage { Content = collectionView });

			var handler = Assert.IsType<CollectionViewHandler2>(collectionView.Handler);
			var native = handler.Controller.CollectionView;
			await AssertEventually(() => native.Window is not null && !native.Bounds.IsEmpty,
				message: "The empty native CollectionView should be displayed before items are added.");

			for (int i = 0; i < itemCount; i++)
			{
				items.Add($"Item {i}");
			}

			await AssertEventually(() => native.NumberOfItemsInSection(0) == itemCount && native.VisibleCells.Length > 0,
				message: "UIKit should display cells for the incrementally added items before the page is popped.");

			var nativeReference = new WeakReference(native);
			await navPage.PopAsync();
			return nativeReference;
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
