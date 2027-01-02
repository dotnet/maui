using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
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
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ActivityIndicatorStaysVisibleAfterCellReuse2(bool wrapInGrid) =>
			VerifyActivityIndicatorAfterCellReuse(wrapInGrid);

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task WillDisplayCellRecoversActivityIndicator(bool useHandler2, bool hasVisibilityOverride) =>
			useHandler2
				? VerifyActivityIndicatorOnWillDisplayCell<CollectionViewHandler2>(handler => handler.Controller.CollectionView, hasVisibilityOverride)
#pragma warning disable CS0618 // Exercise the legacy display callback as well.
				: VerifyActivityIndicatorOnWillDisplayCell<CollectionViewHandler>(handler => handler.Controller.CollectionView, hasVisibilityOverride);
#pragma warning restore CS0618

		async Task VerifyActivityIndicatorOnWillDisplayCell<THandler>(
			Func<THandler, UICollectionView> getPlatformView, bool hasVisibilityOverride)
			where THandler : class, IElementHandler
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, THandler>();
				if (hasVisibilityOverride)
					handlers.AddHandler<ActivityIndicator, HiddenActivityIndicatorHandler>();
			}));

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { 0 },
				ItemTemplate = new DataTemplate(() => new ActivityIndicator { IsRunning = true, HeightRequest = 32 })
			};

			await CreateHandlerAndAddToWindow<THandler>(collectionView, async handler =>
			{
				var platformView = getPlatformView(handler);
				var indexPath = NSIndexPath.FromItemSection(0, 0);
				await AssertEventually(() => platformView.CellForItem(indexPath)?.Window is not null);
				var cell = platformView.CellForItem(indexPath);
				var delegator = Assert.IsAssignableFrom<UICollectionViewDelegate>(platformView.Delegate);
#pragma warning disable CS0618 // Type or member is obsolete
				var platformHandler = cell switch
				{
					TemplatedCell legacyCell => legacyCell.PlatformHandler,
					TemplatedCell2 cell2 => cell2.PlatformHandler,
					_ => throw new InvalidOperationException("Expected a templated collection view cell.")
				};
#pragma warning restore CS0618 // Type or member is obsolete
				var activityIndicator = Assert.IsAssignableFrom<IActivityIndicator>(platformHandler.VirtualView);
				var nativeIndicator = Assert.IsType<MauiActivityIndicator>(platformHandler.PlatformView);
				Assert.True(activityIndicator.IsRunning);
				Assert.Equal(Visibility.Visible, activityIndicator.Visibility);
				platformHandler.UpdateValue(nameof(IActivityIndicator.Visibility));
				Assert.Equal(hasVisibilityOverride, nativeIndicator.Hidden);

				nativeIndicator.StopAnimating();
				nativeIndicator.Hidden = true;
				Assert.False(nativeIndicator.IsAnimating);

				// Invoke the installed callback and assert before UIKit can lay out the cell again.
				delegator.WillDisplayCell(platformView, cell, indexPath);

				Assert.True(nativeIndicator.IsAnimating);
				Assert.Equal(hasVisibilityOverride, nativeIndicator.Hidden);
			});
		}

		sealed class HiddenActivityIndicatorHandler : ActivityIndicatorHandler
		{
			static readonly PropertyMapper<IActivityIndicator, IActivityIndicatorHandler> HiddenMapper = new(Mapper);

			static HiddenActivityIndicatorHandler() =>
				HiddenMapper.AppendToMapping(nameof(IActivityIndicator.Visibility), (handler, _) => handler.PlatformView.Hidden = true);

			public HiddenActivityIndicatorHandler() : base(HiddenMapper)
			{
			}
		}

		[Fact]
		public Task ResumeActivityIndicatorsDoesNotAllocateForLegacyLayout() =>
			InvokeOnMainThreadAsync(() =>
			{
				var layout = new LegacyTestLayout { Children = { new Label() } };

				Assert.Equal(0L, MeasureResumeActivityIndicatorsAllocations(layout));
			});

#pragma warning disable CS0618 // Use legacy child storage without changing global compatibility settings.
		sealed class LegacyTestLayout : Microsoft.Maui.Controls.Compatibility.Layout<View>
		{
			[Obsolete]
			protected override void LayoutChildren(double x, double y, double width, double height)
			{
			}


		}
#pragma warning restore CS0618

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ResumeActivityIndicatorsSkipsSwipeActions(bool clearUnusedDirection) =>
			InvokeOnMainThreadAsync(() =>
			{
				var swipeView = new SwipeView { Content = new Label(), BindingContext = new object() };
				if (clearUnusedDirection)
					swipeView.LeftItems = null;

				Assert.Equal(0L, MeasureResumeActivityIndicatorsAllocations(swipeView));
			});

		// On Mono a single stray object is occasionally counted during the measurement.
		// An allocation made by ResumeActivityIndicators itself shows up in every round.
		static long MeasureResumeActivityIndicatorsAllocations(IVisualTreeElement element)
		{
			TemplateHelpers.ResumeActivityIndicators(element);

			long fewest = long.MaxValue;
			for (int round = 0; round < 5; round++)
			{
				long before = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < 100; i++)
					TemplateHelpers.ResumeActivityIndicators(element);
				fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - before);
			}

			return fewest;
		}

		async Task VerifyActivityIndicatorAfterCellReuse(bool wrapInGrid)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler2>();
			}));

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, 300).ToArray(),
				ItemTemplate = new DataTemplate(() =>
				{
					var indicator = new ActivityIndicator
					{
						IsRunning = true,
						WidthRequest = 32,
						HeightRequest = 32,
						HorizontalOptions = LayoutOptions.Center,
						VerticalOptions = LayoutOptions.Center
					};
					return wrapInGrid ? new Grid { indicator } : (View)indicator;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platformView = handler.Controller.CollectionView;
				await AssertEventually(() => platformView.VisibleCells.Length > 0);
				var displayedItems = new Dictionary<UICollectionViewCell, nint>();
				var visibleItems = new Dictionary<UICollectionViewCell, nint>();
				var reusedCell = false;

				foreach (var index in new[] { 0, 60, 120, 180, 240, 0 })
				{
					collectionView.ScrollTo(index, position: ScrollToPosition.Start, animate: false);
					await AssertEventually(() =>
					{
						var paths = platformView.IndexPathsForVisibleItems;
						if (!paths.Any(path => path.Item == index))
							return false;

						visibleItems.Clear();
						foreach (var path in paths)
						{
							var cell = platformView.CellForItem(path);
							// A partially visible cell can have its centered spinner outside the viewport.
							if (cell?.Window is null || cell.Frame.IsEmpty || !platformView.Bounds.Contains(cell.Frame))
								continue;

							var root = Assert.Single(cell.ContentView.Subviews);
							var indicator = Assert.IsType<MauiActivityIndicator>(wrapInGrid ? Assert.Single(root.Subviews) : root);
							if (indicator.Hidden || !indicator.IsAnimating)
								return false;

							visibleItems.Add(cell, path.Item);
						}

						return visibleItems.Count > 0;
					}, message: $"Item {index} should be visible and spinners in fully visible cells should be animating and not hidden.");

					foreach (var (cell, item) in visibleItems)
					{
						if (displayedItems.TryGetValue(cell, out var previousItem) && previousItem != item)
							reusedCell = true;
						displayedItems[cell] = item;
					}
				}

				Assert.True(reusedCell, "At least one native cell should have displayed two different items.");
			});
		}

		[Fact]
		public async Task DisconnectingOwnerDuringFirstBindRemovesUnwrappedNativeContent()
		{
			SetupBuilder();
			var collectionView = new CollectionView();

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				using var cell = new TemplatedCell2(CGRect.Empty);
				var root = new Grid { Shadow = new Shadow { Brush = Brush.Black } };
				UIView underlying = null;
				collectionView.ChildAdded += (_, args) =>
				{
					if (!ReferenceEquals(args.Element, root))
						return;

					var rootHandler = Assert.IsAssignableFrom<IPlatformViewHandler>(root.Handler);
					var wrapper = Assert.IsType<WrapperView>(cell.PlatformView);
					underlying = rootHandler.PlatformView;
					Assert.Same(cell.ContentView, wrapper.Superview);
					Assert.Same(wrapper, underlying.Superview);
					((IElementHandler)handler).DisconnectHandler();
					Assert.Same(cell.ContentView, underlying.Superview);
				};

				cell.Bind(new DataTemplate(() => root), new object(), collectionView);

				Assert.NotNull(underlying);
				Assert.Null(underlying.Superview);
				Assert.Empty(cell.ContentView.Subviews);
				Assert.Null(cell.PlatformView);
				Assert.Null(root.Handler);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DisconnectingOwnerDuringBindAllowsSameTemplateRecovery(bool rebind)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView();
				var ownerHandler = CreateHandler<CollectionViewHandler2>(collectionView);
				using var cell = new TemplatedCell2(CGRect.Empty);
				var abandoned = new Grid { new Label { Text = "Old item" } };
				var replacement = new Grid { new Label { Text = "New item" } };
				var created = 0;
				var template = new DataTemplate(() => created++ == 0 ? abandoned : replacement);
				var disconnectingContext = new object();
				var recoveredContext = new object();

				if (rebind)
				{
					cell.Bind(template, new object(), collectionView);
					cell.Unbind();
					Assert.Null(abandoned.Parent);
					Assert.NotNull(abandoned.Handler);

					abandoned.BindingContextChanged += (_, _) =>
					{
						if (ReferenceEquals(abandoned.BindingContext, disconnectingContext))
							((IElementHandler)ownerHandler).DisconnectHandler();
					};
				}
				else
				{
					collectionView.ChildAdded += (_, args) =>
					{
						if (ReferenceEquals(args.Element, abandoned))
							((IElementHandler)ownerHandler).DisconnectHandler();
					};
				}

				cell.Bind(template, disconnectingContext, collectionView);

				Assert.Null(collectionView.Handler);
				Assert.Null(abandoned.Parent);
				Assert.Null(abandoned.Handler);
				Assert.Null(cell.CurrentTemplate);
				Assert.Null(cell.PlatformView);
				Assert.Null(cell.PlatformHandler);
				Assert.Empty(cell.ContentView.Subviews);

				CreateHandler<CollectionViewHandler2>(collectionView);
				cell.Bind(template, recoveredContext, collectionView);

				Assert.Equal(2, created);
				Assert.Same(recoveredContext, replacement.BindingContext);
				Assert.Same(collectionView, replacement.Parent);
				Assert.Same(replacement.Handler, cell.PlatformHandler);
				Assert.Same(Assert.Single(cell.ContentView.Subviews), cell.PlatformView);
				collectionView.DisconnectHandlers();
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReplacingSupplementaryViewClearsContextBeforeRemovingChild(bool templated)
		{
			SetupBuilder();
			var context = new object();
			var collectionView = new CollectionView { BindingContext = context };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, _ =>
			{
				using var cell = new TemplatedCell2(CGRect.Empty)
				{
					isHeaderOrFooterChanged = true,
					isSupplementaryView = true
				};
				var child = new Label { Text = "Old header" };
				var header = new Grid { child };
				HandlerProperties.SetDisconnectPolicy(header, HandlerDisconnectPolicy.Manual);
				if (templated)
					cell.Bind(new DataTemplate(() => header), context, collectionView);
				else
					cell.Bind(header, collectionView);
				Assert.Same(context, header.BindingContext);
				Assert.Same(collectionView, header.Parent);
				var childHandler = child.Handler;
				Assert.NotNull(childHandler);
				var headerHandler = header.Handler;
				var oldPlatformView = cell.PlatformView;

				var notifications = new List<string>();
				header.BindingContextChanged += (_, _) =>
				{
					Assert.Null(header.BindingContext);
					Assert.Same(collectionView, header.Parent);
					notifications.Add(nameof(header.BindingContextChanged));
				};
				collectionView.ChildRemoved += (_, args) =>
				{
					if (ReferenceEquals(args.Element, header))
					{
						Assert.Null(header.BindingContext);
						Assert.Same(cell.ContentView, oldPlatformView.Superview);
						notifications.Add(nameof(collectionView.ChildRemoved));
					}
				};

				cell.Bind(new DataTemplate(() => new Label { Text = "New header" }), null, collectionView);

				Assert.Equal(new[] { nameof(header.BindingContextChanged), nameof(collectionView.ChildRemoved) }, notifications);
				Assert.Null(header.Parent);
				Assert.Null(oldPlatformView.Superview);
				Assert.Same(headerHandler, header.Handler);
				Assert.Same(childHandler, child.Handler);
			});
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, false)]
		[InlineData(true, true)]
		public async Task ReplacingSupplementaryViewDisconnectsOnlyRetiredTemplateDescendants(bool templated, bool reparentOnContextChange)
		{
			SetupBuilder();
			var collectionView = new CollectionView();

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, _ =>
			{
				using var cell = new TemplatedCell2(CGRect.Empty)
				{
					isHeaderOrFooterChanged = true,
					isSupplementaryView = true
				};
				var child = new Label { Text = "Old header" };
				var newParent = new Grid();
				if (templated)
				{
					cell.Bind(new DataTemplate(() =>
					{
						var root = new Grid { child };
						if (reparentOnContextChange)
						{
							root.BindingContextChanged += (sender, _) =>
							{
								if (sender is Grid { BindingContext: null } detachedRoot)
								{
									collectionView.RemoveLogicalChild(detachedRoot);
									newParent.AddLogicalChild(detachedRoot);
								}
							};
						}

						return root;
					}), new object(), collectionView);
				}
				else
					cell.Bind(new Grid { child }, collectionView);
				var childHandler = child.Handler;
				Assert.NotNull(childHandler);

				cell.Bind(new DataTemplate(() => new Label { Text = "New header" }), null, collectionView);

				if (templated && !reparentOnContextChange)
					Assert.Null(child.Handler);
				else
					Assert.Same(childHandler, child.Handler);
				if (reparentOnContextChange)
					Assert.Same(newParent, child.Parent.Parent);
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task DisconnectingOwnerDuringSupplementaryReplacementRemovesUnwrappedNativeContent()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView();
				var ownerHandler = CreateHandler<CollectionViewHandler2>(collectionView);
				using var cell = new TemplatedCell2(CGRect.Empty)
				{
					isHeaderOrFooterChanged = true,
					isSupplementaryView = true
				};
				var header = new Grid { Shadow = new Shadow { Brush = Brush.Black } };
				cell.Bind(new DataTemplate(() => header), new object(), collectionView);
				var wrapper = Assert.IsType<WrapperView>(cell.PlatformView);
				var underlying = cell.PlatformHandler.PlatformView;
				Assert.Same(cell.ContentView, wrapper.Superview);
				Assert.Same(wrapper, underlying.Superview);
				header.BindingContextChanged += (_, _) =>
				{
					if (header.BindingContext is not null)
						return;

					((IElementHandler)ownerHandler).DisconnectHandler();
					Assert.Same(cell.ContentView, underlying.Superview);
				};

				var replacement = new Label { Text = "New header" };
				var replacementTemplate = new DataTemplate(() => replacement);
				cell.Bind(replacementTemplate, new object(), collectionView);

				Assert.Null(collectionView.Handler);
				Assert.Null(header.Handler);
				Assert.Null(wrapper.Superview);
				Assert.Null(underlying.Superview);
				Assert.Null(cell.PlatformView);
				Assert.Null(cell.PlatformHandler);
				Assert.Empty(cell.ContentView.Subviews);

				CreateHandler<CollectionViewHandler2>(collectionView);
				var recoveredContext = new object();
				cell.Bind(replacementTemplate, recoveredContext, collectionView);

				Assert.Same(recoveredContext, replacement.BindingContext);
				Assert.Same(collectionView, replacement.Parent);
				Assert.Same(replacement.Handler, cell.PlatformHandler);
				Assert.Same(cell.PlatformView, Assert.Single(cell.ContentView.Subviews));
				collectionView.DisconnectHandlers();
			});
		}

		[Fact]
		public async Task ReplacingTemplatedSupplementaryViewPreservesContextWhenReparentedOnRemoval()
		{
			SetupBuilder();
			var collectionView = new CollectionView();

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, _ =>
			{
				using var cell = new TemplatedCell2(CGRect.Empty)
				{
					isHeaderOrFooterChanged = true,
					isSupplementaryView = true
				};
				var child = new Label { Text = "Old header" };
				var header = new Grid { child };
				cell.Bind(new DataTemplate(() => header), new object(), collectionView);
				Assert.Same(collectionView, header.Parent);
				var headerHandler = header.Handler;
				var childHandler = child.Handler;
				Assert.NotNull(headerHandler);
				Assert.NotNull(childHandler);
				var oldPlatformView = cell.PlatformView;

				var newContext = new object();
				var newParent = new Grid();
				using var newPlatformParent = new UIView();
				collectionView.ChildRemoved += (_, args) =>
				{
					if (ReferenceEquals(args.Element, header))
					{
						newParent.AddLogicalChild(header);
						header.BindingContext = newContext;
						newPlatformParent.AddSubview(oldPlatformView);
					}
				};

				cell.Bind(new DataTemplate(() => new Label { Text = "New header" }), null, collectionView);

				Assert.Same(newParent, header.Parent);
				Assert.Same(newContext, header.BindingContext);
				Assert.Same(newContext, child.BindingContext);
				Assert.Same(headerHandler, header.Handler);
				Assert.Same(childHandler, child.Handler);
				Assert.Same(newPlatformParent, oldPlatformView.Superview);
			});
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		public async Task DisconnectingOwnerDuringSupplementaryBindDisconnectsOnlyTemplateHandlers(bool templated, bool duringRealization)
		{
			SetupBuilder();
			var collectionView = new CollectionView();

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				using var cell = new TemplatedCell2(CGRect.Empty) { isSupplementaryView = true };
				var child = new Label { Text = "Header" };
				var header = new Grid { child };
				var disconnected = false;
				UIView attachedPlatformView = null;

				void DisconnectOwner()
				{
					if (disconnected)
						return;

					disconnected = true;
					Assert.NotNull(header.Handler);
					Assert.NotNull(child.Handler);
					((IElementHandler)handler).DisconnectHandler();
					if (templated && !duringRealization)
					{
						Assert.Null(header.Handler);
						Assert.Null(child.Handler);
					}
				}

				if (duringRealization)
					child.HandlerChanged += (_, _) => DisconnectOwner();
				else
					collectionView.ChildAdded += (_, args) =>
					{
						if (ReferenceEquals(args.Element, header))
						{
							attachedPlatformView = cell.PlatformView;
							Assert.Same(cell.ContentView, attachedPlatformView.Superview);
							DisconnectOwner();
						}
					};

				if (templated)
					cell.Bind(new DataTemplate(() => header), new object(), collectionView);
				else
					cell.Bind(header, collectionView);

				Assert.True(disconnected);
				Assert.Null(collectionView.Handler);
				if (templated)
				{
					Assert.Null(header.Handler);
					Assert.Null(child.Handler);
					Assert.Null(cell.PlatformView);
					Assert.Null(cell.CurrentTemplate);
					if (duringRealization)
						Assert.Null(header.Parent);
					else
						Assert.Null(attachedPlatformView.Superview);
				}
				else
				{
					Assert.NotNull(header.Handler);
					Assert.NotNull(child.Handler);
				}
			});
		}

		[Fact]
		public async Task DisconnectingOwnerDuringSupplementaryRealizationPreservesAdoptedTemplate()
		{
			SetupBuilder();
			var collectionView = new CollectionView();
			var destination = new Grid();

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				using var cell = new TemplatedCell2(CGRect.Empty) { isSupplementaryView = true };
				var destinationHandler = CreateHandler<LayoutHandler>(destination);
				var child = new Label { Text = "Header" };
				var header = new Grid { child };
				IElementHandler headerHandler = null;
				IElementHandler childHandler = null;
				child.HandlerChanged += (_, _) =>
				{
					if (child.Handler is null || childHandler is not null)
						return;

					headerHandler = header.Handler;
					childHandler = child.Handler;
					destination.Add(header);
					((IElementHandler)handler).DisconnectHandler();
				};

				cell.Bind(new DataTemplate(() => header), new object(), collectionView);

				Assert.NotNull(headerHandler);
				Assert.NotNull(childHandler);
				Assert.Null(collectionView.Handler);
				Assert.Same(destination, header.Parent);
				Assert.Same(headerHandler, header.Handler);
				Assert.Same(childHandler, child.Handler);
				Assert.Same(destinationHandler.PlatformView, header.ToPlatform(MauiContext).Superview);
				Assert.Null(cell.PlatformView);
				destination.DisconnectHandlers();
			});
		}

		[Fact]
		public async Task DisconnectingOwnerDuringSupplementaryBindPreservesAdoptedWrappedTemplate()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView();
				var ownerHandler = CreateHandler<CollectionViewHandler2>(collectionView);
				var destination = new Grid();
				var destinationHandler = CreateHandler<LayoutHandler>(destination);
				using var cell = new TemplatedCell2(CGRect.Empty) { isSupplementaryView = true };
				var child = new Label { Text = "Header" };
				var header = new Grid { Shadow = new Shadow { Brush = Brush.Black }, Children = { child } };
				IPlatformViewHandler headerHandler = null;
				IElementHandler childHandler = null;
				UIView wrapper = null;
				UIView underlying = null;
				collectionView.ChildAdded += (_, args) =>
				{
					if (!ReferenceEquals(args.Element, header))
						return;

					headerHandler = Assert.IsAssignableFrom<IPlatformViewHandler>(header.Handler);
					childHandler = Assert.IsAssignableFrom<IElementHandler>(child.Handler);
					wrapper = Assert.IsType<WrapperView>(cell.PlatformView);
					underlying = headerHandler.PlatformView;
					Assert.Same(cell.ContentView, wrapper.Superview);
					Assert.Same(wrapper, underlying.Superview);

					Assert.True(collectionView.RemoveLogicalChild(header));
					destination.Add(header);
					Assert.Same(destinationHandler.PlatformView, wrapper.Superview);
					((IElementHandler)ownerHandler).DisconnectHandler();
				};

				cell.Bind(new DataTemplate(() => header), new object(), collectionView);

				Assert.Null(collectionView.Handler);
				Assert.Null(cell.PlatformHandler);
				Assert.Null(cell.PlatformView);
				Assert.Empty(cell.ContentView.Subviews);
				Assert.Same(destination, header.Parent);
				Assert.Same(headerHandler, header.Handler);
				Assert.Same(childHandler, child.Handler);
				Assert.Same(destinationHandler.PlatformView, wrapper.Superview);
				Assert.Same(wrapper, underlying.Superview);
				destination.DisconnectHandlers();
			});
		}

		[Fact]
		public async Task CollectionViewDoesNotAdjustContentInsetsByDefault()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				WidthRequest = 300,
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" }
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				var nativeCollectionView = handler.Controller.CollectionView;

				Assert.Equal(
					UIScrollViewContentInsetAdjustmentBehavior.Never,
					nativeCollectionView.ContentInsetAdjustmentBehavior);
			});
		}

#if IOS
		[Fact]
		public async Task CollectionViewKeepsFirstItemBelowNavigationBarWithAutomaticInsets()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, AutomaticInsetsCollectionViewHandler>();
			}));

			var collectionView = new CollectionView
			{
				ItemTemplate = new DataTemplate(() => new Label { Text = "Item", HeightRequest = 50 }),
				ItemsSource = Enumerable.Range(0, 100).ToArray()
			};
			var page = new ContentPage
			{
				Title = "CollectionView insets",
				SafeAreaEdges = SafeAreaEdges.None,
				Content = collectionView
			};
			var navigationPage = new NavigationPage(page)
			{
				BarBackgroundColor = Colors.Transparent
			};

			await CreateHandlerAndAddToWindow(navigationPage, async () =>
			{
				var handler = Assert.IsType<AutomaticInsetsCollectionViewHandler>(collectionView.Handler);
				var nativeCollectionView = handler.Controller.CollectionView;
				var navigationController = Assert.IsAssignableFrom<UINavigationController>(
					((IPlatformViewHandler)navigationPage.Handler).ViewController);
				var bar = navigationController.NavigationBar;
				using var firstItem = NSIndexPath.FromItemSection(0, 0);

				Assert.Equal(UIScrollViewContentInsetAdjustmentBehavior.Always,
					nativeCollectionView.ContentInsetAdjustmentBehavior);
				Assert.False(navigationController.NavigationBarHidden);
				await AssertEventually(() => bar.Window is not null && bar.Bounds.Height > 0 &&
					nativeCollectionView.Window == bar.Window && nativeCollectionView.AdjustedContentInset.Top > 0 &&
					nativeCollectionView.CellForItem(firstItem) is not null,
					message: "The navigation bar and the opted-in collection did not lay out with an adjusted top inset.");

				AssertFirstItemBelowBar();

				nativeCollectionView.SetContentOffset(new CGPoint(nativeCollectionView.ContentOffset.X, 250), false);
				Assert.True(nativeCollectionView.ContentOffset.Y > 0, "The collection must be scrolled before replacing its source.");

				collectionView.ItemsSource = Enumerable.Range(100, 90).ToArray();

				Assert.InRange((double)(nativeCollectionView.ContentOffset.Y + nativeCollectionView.AdjustedContentInset.Top), -0.5, 0.5);
				await AssertEventually(() => nativeCollectionView.NumberOfItemsInSection(0) == 90 &&
					nativeCollectionView.CellForItem(firstItem) is not null,
					message: "The collection did not lay out its first cell after replacing ItemsSource.");
				AssertFirstItemBelowBar();

				void AssertFirstItemBelowBar()
				{
					var window = nativeCollectionView.Window;
					var barFrame = bar.ConvertRectToView(bar.Bounds, window);
					var collectionFrame = nativeCollectionView.ConvertRectToView(nativeCollectionView.Bounds, window);
					var cell = Assert.IsAssignableFrom<UICollectionViewCell>(nativeCollectionView.CellForItem(firstItem));
					var cellFrame = cell.ConvertRectToView(cell.Bounds, window);

					Assert.True(collectionFrame.Top < barFrame.Bottom - 0.5, "The collection must extend beneath the navigation bar.");
					Assert.True(nativeCollectionView.AdjustedContentInset.Top > 0);
					Assert.True(cellFrame.Top >= barFrame.Bottom - 0.5,
						$"The first cell starts at y={cellFrame.Top}, under the navigation bar that ends at y={barFrame.Bottom}.");
				}
			});
		}

		public class AutomaticInsetsCollectionViewHandler : CollectionViewHandler2
		{
			protected override ItemsViewController2<ReorderableItemsView> CreateController(
				ReorderableItemsView itemsView, UICollectionViewLayout layout) =>
				new AutomaticInsetsCollectionViewController(itemsView, layout);
		}

		class AutomaticInsetsCollectionViewController(ReorderableItemsView itemsView, UICollectionViewLayout layout)
			: ReorderableItemsViewController2<ReorderableItemsView>(itemsView, layout)
		{
			public override void LoadView()
			{
				base.LoadView();
				CollectionView.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Always;
			}
		}
#endif

		[Fact]
		public async Task DisconnectingOwnerCleansUpDescendantAfterOrdinaryCellUnbind()
		{
			SetupBuilder();
			var collectionView = new CollectionView();

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				var child = new Label { Text = "Item" };
				var root = UnbindCell(collectionView, child);

				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();

				Assert.True(IsAlive(root));
				Assert.NotNull(child.Handler);
				((IElementHandler)handler).DisconnectHandler();
				Assert.Null(child.Handler);
			});

			[MethodImpl(MethodImplOptions.NoInlining)]
			static WeakReference<Grid> UnbindCell(CollectionView owner, Label child)
			{
				using var cell = new TemplatedCell2(CGRect.Empty);
				var root = new Grid { child };
				cell.Bind(new DataTemplate(() => root), new object(), owner);
				Assert.Same(owner, root.Parent);
				var childHandler = child.Handler;
				Assert.NotNull(childHandler);

				cell.Unbind();

				Assert.Null(root.Parent);
				Assert.Same(childHandler, child.Handler);
				return new(root);
			}

			[MethodImpl(MethodImplOptions.NoInlining)]
			static bool IsAlive(WeakReference<Grid> root) => root.TryGetTarget(out _);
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

		[Fact(DisplayName = "CollectionView ScrollTo Does Not Dispose An Equal Index Path")]
		public Task ScrollToDoesNotDisposeEqualIndexPath() =>
#pragma warning disable CS0618 // The legacy handler is still supported and has the same ScrollTo code path.
			ScrollToDoesNotDisposeEqualIndexPathHelper<CollectionViewHandler>();
#pragma warning restore CS0618

		[Fact(DisplayName = "CollectionViewHandler2 ScrollTo Does Not Dispose An Equal Index Path")]
		public Task ScrollToDoesNotDisposeEqualIndexPath2() =>
			ScrollToDoesNotDisposeEqualIndexPathHelper<CollectionViewHandler2>();

		async Task ScrollToDoesNotDisposeEqualIndexPathHelper<THandler>()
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

			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				WidthRequest = 300,
				ItemsSource = Enumerable.Range(0, 20).Select(i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<THandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(collectionView.Frame, collectionView);

				// Small index paths are tagged pointers, so this shares its managed wrapper with the
				// index path ScrollTo creates for item 0. Other components (e.g. Shell flyout cells)
				// may hold such a path; ScrollTo must not dispose it (issue #41588).
				var heldElsewhere = NSIndexPath.FromItemSection(0, 0);
				Assert.NotEqual<IntPtr>(IntPtr.Zero, heldElsewhere.Handle);

				collectionView.ScrollTo(10, animate: false);
				collectionView.ScrollTo(0, animate: false);

				Assert.NotEqual<IntPtr>(IntPtr.Zero, heldElsewhere.Handle);
				Assert.Equal(0, (int)heldElsewhere.Item);
				GC.KeepAlive(heldElsewhere);
			});
		}

		[Fact]
		public async Task InitiallyHiddenCollectionViewDisplaysItemsAddedBeforeItsParentIsShown()
		{
			SetupItemRemeasureBuilder();

			var items = new ObservableCollection<string>();
			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};
			var hiddenParent = new Grid { IsVisible = false, Children = { collectionView } };
			var host = new Grid
			{
				RowDefinitions = { new RowDefinition { Height = GridLength.Auto } },
				Children = { hiddenParent }
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(host, async _ =>
			{
				var handler = Assert.IsType<CollectionViewHandler2>(collectionView.Handler);
				var nativeView = handler.Controller.CollectionView;
				Assert.Equal(Visibility.Collapsed, ((IView)collectionView).Visibility);
				Assert.True(nativeView.Hidden);

				const string item = "Loaded while hidden";
				items.Add(item);
				hiddenParent.IsVisible = true;

				var firstRow = NSIndexPath.FromItemSection(0, 0);
				Assert.Equal(Visibility.Visible, ((IView)collectionView).Visibility);
				Assert.False(nativeView.Hidden);
				await AssertEventually(() =>
					nativeView.CellForItem(firstRow) is TemplatedCell2 cell &&
					cell.PlatformHandler?.PlatformView is UILabel { Hidden: false, Text: item } label &&
					label.Window is not null && !label.Bounds.IsEmpty,
					message: "The item added while hidden should be laid out and visible after revealing the parent.");
				Assert.Equal(1, (int)nativeView.NumberOfItemsInSection(0));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HiddenCollectionViewReloadsAfterResizingAndRemovingItem(bool hideAncestor)
		{
			SetupItemRemeasureBuilder();

			var items = new ObservableCollection<ResizableItem>(Enumerable.Range(0, 12).Select(_ => new ResizableItem()));
			var collectionView = CreateResizableItemsCollectionView(items, ItemsLayoutOrientation.Vertical);
			var panel = new Grid { collectionView };
			var host = new Grid { panel };
			VisualElement visibilityTarget = hideAncestor ? panel : collectionView;
			var nextItem = items[2];

			await CreateHandlerAndAddToWindow<LayoutHandler>(host, async _ =>
			{
				var handler = Assert.IsType<CollectionViewHandler2>(collectionView.Handler);
				var controller = handler.Controller;
				var nativeView = Assert.IsType<MauiCollectionView>(controller.CollectionView);
				var secondRow = NSIndexPath.FromItemSection(1, 0);
				await AssertEventually(() => nativeView.CellForItem(secondRow) is TemplatedCell2 { MeasureInvalidated: false });
				Assert.Equal(12, (int)nativeView.NumberOfItemsInSection(0));

				var cell = Assert.IsType<TemplatedCell2>(nativeView.CellForItem(secondRow));
				// Hiding an ancestor also changes the effective visibility of the template.
				// Queue its resize while it is still attached to the native collection.
				if (hideAncestor)
				{
					items[1].Size = 40;
					Assert.True(cell.MeasureInvalidated, "The resize must invalidate the realized cell.");
					Assert.True(nativeView.NeedsCellLayout, "The resize must queue native cell layout.");
				}

				visibilityTarget.IsVisible = false;
				Assert.Equal(Visibility.Collapsed, ((IView)collectionView).Visibility);
				Assert.True(nativeView.Hidden, "The native collection must be hidden before removing the item.");

				if (!hideAncestor)
				{
					items[1].Size = 40;
					Assert.True(cell.MeasureInvalidated, "The resize must invalidate the realized cell.");
				}
				items.RemoveAt(1);
				Assert.True(nativeView.NeedsCellLayout, "The hidden collection must still have pending cell layout after the removal.");

				// Exercise the controller's layout callback before showing the list can reload it.
				controller.ViewWillLayoutSubviews();
				Assert.True(nativeView.NeedsCellLayout, "Layout must not consume the pending resize while the native item count is stale.");

				visibilityTarget.IsVisible = true;
				Assert.Equal(Visibility.Visible, ((IView)collectionView).Visibility);
				Assert.False(nativeView.Hidden);
				controller.ViewWillLayoutSubviews();
				Assert.Equal(11, (int)nativeView.NumberOfItemsInSection(0));
				await AssertEventually(() => nativeView.CellForItem(secondRow) is TemplatedCell2 nextCell &&
					ReferenceEquals((nextCell.PlatformHandler?.VirtualView as Label)?.BindingContext, nextItem));
			});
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
