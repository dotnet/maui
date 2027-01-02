using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
#if IOS || MACCATALYST
using Microsoft.Maui.Controls.Handlers.Items2;
#endif
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;
using System.Diagnostics.CodeAnalysis;
using Xunit.Sdk;

namespace Microsoft.Maui.DeviceTests.Memory;

[Category(TestCategory.Memory)]
#if IOS || MACCATALYST
// This base class exercises PhoneFlyoutPageRenderer on iOS/MacCatalyst; the
// MemoryTests_FlyoutViewHandler subclass overrides registration to exercise FlyoutViewHandler.
[Trait(RendererHandlerVariant.FlyoutViewVariantTraitName, RendererHandlerVariant.PhoneFlyoutPageRenderer)] // See RendererHandlerVariant.cs
#endif
// This base class exercises TabbedRenderer on iOS/MacCatalyst; the
// MemoryTests_TabbedViewHandler subclass overrides registration to exercise TabbedViewHandler
// instead, so PagesDoNotLeak(typeof(TabbedPage)) runs against both variants.
[Trait(RendererHandlerVariant.TabbedViewVariantTraitName, RendererHandlerVariant.TabbedRenderer)] // See RendererHandlerVariant.cs
public class MemoryTests : ControlsHandlerTestBase
{
	void SetupBuilder(bool includeNavigationViewHandler = true)
	{
		EnsureHandlerCreated(builder =>
		{
			builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<ActivityIndicator, ActivityIndicatorHandler>();
				handlers.AddHandler<Border, BorderHandler>();
				handlers.AddHandler<BoxView, BoxViewHandler>();
				handlers.AddHandler<Button, ButtonHandler>();
				handlers.AddHandler<ContentButton, ContentButtonHandler>();
#if IOS || MACCATALYST
				handlers.AddHandler<CarouselView, CarouselViewHandler2>();
				handlers.AddHandler<CollectionView, CollectionViewHandler2>();
#else
				handlers.AddHandler<CarouselView, CarouselViewHandler>();
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
#endif
				handlers.AddHandler<CheckBox, CheckBoxHandler>();
				handlers.AddHandler<DatePicker, DatePickerHandler>();
				handlers.AddHandler<Shape, ShapeViewHandler>();
				handlers.AddHandler<Entry, EntryHandler>();
				handlers.AddHandler<Editor, EditorHandler>();
#pragma warning disable CS0618 // Type or member is obsolete
				handlers.AddHandler<Frame, FrameRenderer>();
#pragma warning restore CS0618 // Type or member is obsolete
				handlers.AddHandler<GraphicsView, GraphicsViewHandler>();
				handlers.AddHandler<HybridWebView, HybridWebViewHandler>();
				handlers.AddHandler<Label, LabelHandler>();
				handlers.AddHandler<Layout, LayoutHandler>();
				handlers.AddHandler<Picker, PickerHandler>();
				handlers.AddHandler<Polygon, PolygonHandler>();
				handlers.AddHandler<Polyline, PolylineHandler>();
				handlers.AddHandler<ProgressBar, ProgressBarHandler>();
				handlers.AddHandler<IContentView, ContentViewHandler>();
				handlers.AddHandler<Image, ImageHandler>();
				handlers.AddHandler<ImageButton, ImageButtonHandler>();
				handlers.AddHandler<IndicatorView, IndicatorViewHandler>();
				handlers.AddHandler<RadioButton, RadioButtonHandler>();
				handlers.AddHandler<RefreshView, RefreshViewHandler>();
				handlers.AddHandler<IScrollView, ScrollViewHandler>();
				handlers.AddHandler<SearchBar, SearchBarHandler>();
				handlers.AddHandler<Slider, SliderHandler>();
				handlers.AddHandler<Stepper, StepperHandler>();
				handlers.AddHandler<SwipeView, SwipeViewHandler>();
				handlers.AddHandler<Switch, SwitchHandler>();
#pragma warning disable CS0618 // Type or member is obsolete
				handlers.AddHandler<SwitchCell, SwitchCellRenderer>();
				handlers.AddHandler<TableView, TableViewRenderer>();
				handlers.AddHandler<TextCell, TextCellRenderer>();
				handlers.AddHandler<ViewCell, ViewCellRenderer>();
				handlers.AddHandler<ImageCell, ImageCellRenderer>();
				handlers.AddHandler<ListView, ListViewRenderer>();
				handlers.AddHandler<EntryCell, EntryCellRenderer>();
#pragma warning restore CS0618 // Type or member is obsolete
				handlers.AddHandler<TimePicker, TimePickerHandler>();
				handlers.AddHandler<Toolbar, ToolbarHandler>();
				handlers.AddHandler<WebView, WebViewHandler>();

#if IOS || MACCATALYST
				handlers.AddHandler(typeof(NavigationPage), includeNavigationViewHandler ? typeof(NavigationViewHandler) : typeof(NavigationRenderer));
#else
				handlers.AddHandler<NavigationPage, NavigationViewHandler>();
#endif
				RegisterFlyoutPageHandler(handlers);
				RegisterTabbedPageHandler(handlers);
			});
		});
	}

	// The base class exercises PhoneFlyoutPageRenderer on iOS/MacCatalyst; MemoryTests_FlyoutViewHandler
	// overrides this to exercise FlyoutViewHandler instead.
	protected virtual void RegisterFlyoutPageHandler(IMauiHandlersCollection handlers)
	{
#if IOS || MACCATALYST
		handlers.AddHandler<FlyoutPage, PhoneFlyoutPageRenderer>();
#else
		handlers.AddHandler<FlyoutPage, FlyoutViewHandler>();
#endif
	}

	// The base class exercises TabbedRenderer on iOS/MacCatalyst; MemoryTests_TabbedViewHandler
	// overrides this to exercise TabbedViewHandler instead.
	protected virtual void RegisterTabbedPageHandler(IMauiHandlersCollection handlers)
	{
#if IOS || MACCATALYST
		handlers.AddHandler<TabbedPage, TabbedRenderer>();
#else
		handlers.AddHandler<TabbedPage, TabbedViewHandler>();
#endif
	}

	[Theory("Pages Do Not Leak")]
	[InlineData(typeof(ContentPage), true)]
	[InlineData(typeof(NavigationPage), true)]
#if IOS || MACCATALYST
	// Also verify NavigationPage doesn't leak when using the legacy NavigationRenderer, not just
	// the NavigationViewHandler above. See RendererHandlerVariant.cs.
	[InlineData(typeof(NavigationPage), false)]
#endif
	// Issue #27411 (partially) and #33918 have been fixed - NavigationPage no longer leaks on Android
	[InlineData(typeof(TabbedPage), true)]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(ContentPage))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(NavigationPage))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(TabbedPage))]
	public async Task PagesDoNotLeak([DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type type, bool includeNavigationViewHandler)
	{
		SetupBuilder(includeNavigationViewHandler);

		var references = new List<WeakReference>();
		var navPage = new NavigationPage(new ContentPage { Title = "Page 1" });

		await CreateHandlerAndAddToWindow(new Window(navPage), async () =>
		{
			var page = (Page)Activator.CreateInstance(type);
			var pageToWaitFor = page;
			if (page is ContentPage contentPage)
			{
				contentPage.Content = new Label();
			}
			else if (page is NavigationPage navigationPage)
			{
				pageToWaitFor = new ContentPage { Content = new Label() };
				await navigationPage.PushAsync(pageToWaitFor);
			}
			else if (page is TabbedPage tabbedPage)
			{
				pageToWaitFor = new ContentPage { Content = new Label() };
				tabbedPage.Children.Add(pageToWaitFor);
			}

			await navPage.Navigation.PushModalAsync(page);

			references.Add(new(page));
			references.Add(new(page.Handler));
			references.Add(new(page.Handler.PlatformView));

			await OnLoadedAsync(pageToWaitFor);
			if (pageToWaitFor != page)
			{
				references.Add(new(pageToWaitFor));
				references.Add(new(pageToWaitFor.Handler));
				references.Add(new(pageToWaitFor.Handler.PlatformView));
			}

			await navPage.Navigation.PopModalAsync();
		});

		await AssertionExtensions.WaitForGC(references.ToArray());
	}

#if ANDROID
	[Fact("Closed Modal Stops Focus Tracking And Does Not Leak")]
	public async Task ClosedModalStopsFocusTrackingAndDoesNotLeak()
	{
		SetupBuilder();

		var references = new List<WeakReference>();
		var stillObserving = true;
		var navPage = new NavigationPage(new ContentPage { Title = "Page 1" });

		await CreateHandlerAndAddToWindow(new Window(navPage), async () =>
		{
			var focusable = new ContentView { HeightRequest = 50 };
			var page = new ContentPage { Content = new VerticalStackLayout { focusable } };
			await navPage.Navigation.PushModalAsync(page);
			await OnLoadedAsync(focusable);

			var platformView = (global::Android.Views.View)focusable.Handler!.PlatformView!;
			platformView.Focusable = true;
			platformView.FocusableInTouchMode = true;
			Assert.True(focusable.Focus());
			await AssertHelpers.AssertEventually(() => focusable.IsFocused, message: "The modal's view didn't get focus");

			var observer = platformView.ViewTreeObserver!;
			Assert.True(Microsoft.Maui.Platform.PlatformFocusTracker.IsObserving(observer));

			references.Add(new(page));
			references.Add(new(page.Handler));
			references.Add(new(page.Handler.PlatformView));
			references.Add(new(focusable.Handler));
			references.Add(new(platformView));

			await navPage.Navigation.PopModalAsync();
			await AssertHelpers.Wait(() => !Microsoft.Maui.Platform.PlatformFocusTracker.IsObserving(observer));
			stillObserving = Microsoft.Maui.Platform.PlatformFocusTracker.IsObserving(observer);
		});

		await AssertionExtensions.WaitForGC(references.ToArray());
		Assert.False(stillObserving, "The closed modal's window is still observed");
	}

	[Fact("FlyoutPage Detail Navigation Does Not Leak")]
	public async Task FlyoutPageDetailNavigationDoesNotLeak()
	{
		SetupBuilder();

		var references = new List<WeakReference>();

		var initialDetail = new NavigationPage(new ContentPage { Title = "Initial Detail" });

		var flyoutPage = new FlyoutPage
		{
			Flyout = new ContentPage { Title = "Flyout" },
			Detail = initialDetail
		};

		await CreateHandlerAndAddToWindow(new Window(flyoutPage), async () =>
		{
			for (int i = 0; i < 4; i++)
			{
				var detailPage = new ContentPage
				{
					Title = $"Detail {i}",
					Content = new Label { Text = $"Content {i}" }
				};
				var navPage = new NavigationPage(detailPage);

				flyoutPage.Detail = navPage;
				flyoutPage.IsPresented = false;

				await OnLoadedAsync(detailPage);

				references.Add(new(detailPage));
				references.Add(new(navPage));
			}
		});


		// The last page will be alive and attached to the FlyoutPage
		references.RemoveAt(references.Count - 1);
		references.RemoveAt(references.Count - 1);

		await AssertionExtensions.WaitForGC(references.ToArray());
	}
#endif

	[Theory("Handler Does Not Leak")]
	[InlineData(typeof(ActivityIndicator))]
	[InlineData(typeof(Border))]
	[InlineData(typeof(BoxView))]
	[InlineData(typeof(Button))]
	[InlineData(typeof(CarouselView))]
	[InlineData(typeof(ContentButton))]
	[InlineData(typeof(ContentView))]
	[InlineData(typeof(CheckBox))]
	// [InlineData(typeof(DatePicker))] - This test was moved to MemoryTests.cs inside Appium
	[InlineData(typeof(Ellipse))]
	[InlineData(typeof(Entry))]
	[InlineData(typeof(Editor))]
#pragma warning disable CS0618 // Type or member is obsolete
	[InlineData(typeof(Frame))]
#pragma warning restore CS0618 // Type or member is obsolete
	[InlineData(typeof(GraphicsView))]
	[InlineData(typeof(Grid))]
	[InlineData(typeof(StackLayout))]
	[InlineData(typeof(VerticalStackLayout))]
	[InlineData(typeof(HorizontalStackLayout))]
	[InlineData(typeof(AbsoluteLayout))]
	[InlineData(typeof(HybridWebView))]
	[InlineData(typeof(Image))]
	[InlineData(typeof(ImageButton))]
	[InlineData(typeof(IndicatorView))]
	[InlineData(typeof(Line))]
	[InlineData(typeof(Label))]
#pragma warning disable CS0618 // Type or member is obsolete
	[InlineData(typeof(ListView))]
#pragma warning restore CS0618 // Type or member is obsolete
	[InlineData(typeof(Path))]
	[InlineData(typeof(Picker))]
	[InlineData(typeof(Polygon))]
	[InlineData(typeof(Polyline))]
	[InlineData(typeof(ProgressBar))]
	[InlineData(typeof(RadioButton))]
	[InlineData(typeof(Rectangle))]
	[InlineData(typeof(RefreshView))]
	[InlineData(typeof(RoundRectangle))]
	[InlineData(typeof(ScrollView))]
	[InlineData(typeof(SearchBar))]
	[InlineData(typeof(Slider))]
	[InlineData(typeof(Stepper))]
	[InlineData(typeof(SwipeView))]
#if TESTS_FAILS_ON_MACCATALYST //For more information, see: https://github.com/dotnet/maui/issues/35985
	[InlineData(typeof(Switch))]
#endif
	[InlineData(typeof(TimePicker))]
#pragma warning disable CS0618 // Type or member is obsolete
	[InlineData(typeof(TableView))]
#pragma warning restore CS0618 // Type or member is obsolete
	//[InlineData(typeof(WebView))] - This test was moved to MemoryTests.cs inside Appium
	// CollectionViewHandler2 remains rooted in this test; see https://github.com/dotnet/maui/issues/29619.
#if !IOS && !MACCATALYST
	[InlineData(typeof(CollectionView))]
#endif
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(AbsoluteLayout))]
	public async Task HandlerDoesNotLeak([DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type type)
	{
		SetupBuilder();

#if ANDROID
		// NOTE: skip certain controls on older Android devices
#pragma warning disable CS0618 // Type or member is obsolete
		if ((type == typeof(DatePicker) || type == typeof(ListView)) && !OperatingSystem.IsAndroidVersionAtLeast(30))
			return;
#pragma warning restore CS0618 // Type or member is obsolete

		if (type == typeof(HybridWebView) && !OperatingSystem.IsAndroidVersionAtLeast(24))
		{
			return;
		}
#endif

#if IOS
		// NOTE: skip certain controls on older iOS devices
		if (type == typeof(WebView) && !OperatingSystem.IsIOSVersionAtLeast(16))
			return;
#endif

#if !WINDOWS
		if (type == typeof(HybridWebView))
		{
			await Task.Delay(1000);
			var references = await InvokeOnMainThreadAsync(CreateAndDisconnectHybridWebView);
			await AssertionExtensions.WaitForGC(references);
			return;
		}
#endif

		WeakReference viewReference = null;
		WeakReference platformViewReference = null;
		WeakReference handlerReference = null;

		var observable = new ObservableCollection<int> { 1, 2, 3 };

		await InvokeOnMainThreadAsync(async () =>
		{
			var layout = new Grid();
			var view = (View)Activator.CreateInstance(type);
			layout.Add(view);
			if (view is Border border)
			{
				border.StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(10) };
				border.Content = new Label();
			}
#pragma warning disable CS0618 // Type or member is obsolete
			else if (view is ContentView content)
			{
				content.Content = new Label();
			}
			else if (view is ListView listView)
			{
				listView.ItemTemplate = new DataTemplate(() =>
				{
#pragma warning disable CS0618 // Type or member is obsolete
					var cell = new TextCell();
#pragma warning restore CS0618 // Type or member is obsolete
#pragma warning disable CS0618 // Type or member is obsolete
					cell.SetBinding(TextCell.TextProperty, ".");
#pragma warning restore CS0618 // Type or member is obsolete
					return cell;
				});
				listView.ItemsSource = observable;
			}
			else if (view is ItemsView items)
			{
				items.ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				});
				items.ItemsSource = observable;
			}
			else if (view is WebView webView)
			{
				webView.Source = new HtmlWebViewSource { Html = "<p>hi</p>" };
				await Task.Delay(1000);
			}
			else if (view is HybridWebView hybridWebView)
			{
				hybridWebView.HybridRoot = "HybridTestRoot";
				await Task.Delay(1000);
			}
			else if (view is TemplatedView templated)
			{
				templated.ControlTemplate = new ControlTemplate(() =>
					new Border
					{
						StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(10) },
						Content = new Grid { Children = { new Ellipse(), new ContentPresenter() } }
					});
			}
#pragma warning restore CS0618 // Type or member is obsolete
			var handler = CreateHandler<LayoutHandler>(layout);
			var viewHandler = view.Handler;
			Assert.NotNull(viewHandler);

			if (view is HybridWebView)
			{
#if WINDOWS
				// Await WebView2's own readiness API instead of polling or using a fixed delay.
				// EnsureCoreWebView2Async completes exactly when initialization finishes (or
				// immediately if already initialized), so there's no magic timeout/interval to tune.
				if (viewHandler.PlatformView is Microsoft.UI.Xaml.Controls.WebView2 webView2)
				{
					await webView2.EnsureCoreWebView2Async();
				}
#endif
			}

			viewReference = new WeakReference(view);
			handlerReference = new WeakReference(viewHandler);
			platformViewReference = new WeakReference(viewHandler.PlatformView);

			// Explicitly disconnect the child view's handler before letting it fall out of
			// scope. Real apps tear down handlers this way (e.g. when a page/element is
			// removed), and some platform views (e.g. UIStepper on iOS 26+) rely on this
			// deterministic teardown path to release native-side retains that a bare GC
			// pass can't reach on its own.
			if (viewHandler is IViewHandler disconnectableHandler)
			{
				disconnectableHandler.DisconnectHandler();
			}

			view.Handler = null;
		});

		await AssertionExtensions.WaitForGC(viewReference, handlerReference, platformViewReference);
	}

#if !WINDOWS
	// The GC check must start after strong construction locals have left the setup frame.
	[MethodImpl(MethodImplOptions.NoInlining)]
	WeakReference[] CreateAndDisconnectHybridWebView()
	{
		var layout = new Grid();
		var view = new HybridWebView { HybridRoot = "HybridTestRoot" };
		layout.Add(view);
		CreateHandler<LayoutHandler>(layout);

		var viewHandler = view.Handler;
		Assert.NotNull(viewHandler);
		WeakReference[] references =
		[
			new(view),
			new(viewHandler),
			new(viewHandler.PlatformView)
		];

		if (viewHandler is IViewHandler disconnectableHandler)
			disconnectableHandler.DisconnectHandler();

		view.Handler = null;
		return references;
	}
#endif

	[Fact]
	public async Task CachedEmptyItemsDoNotRetainShellSection()
	{
		var (section, items) = await InvokeOnMainThreadAsync(CreateShellSectionWithCachedItems);

		await AssertionExtensions.WaitForGC(section);
		GC.KeepAlive(items);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static (WeakReference Section, IList<ShellContent> Items) CreateShellSectionWithCachedItems()
	{
		var section = new ShellSection();
		var items = section.Items;
		items.Clear();
		Assert.Empty(items);
		return (new WeakReference(section), items);
	}

	[Fact]
	public async Task CachedEmptyTabItemsDoNotRetainTabOrTabBar()
	{
		var (tab, tabBar, items) = await InvokeOnMainThreadAsync(CreateDeclaredTabWithCachedItems);

		await AssertionExtensions.WaitForGC(tab, tabBar);
		GC.KeepAlive(items);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static (WeakReference Tab, WeakReference TabBar, IList<ShellContent> Items) CreateDeclaredTabWithCachedItems()
	{
		var tab = new Tab();
		var items = tab.Items;
		items.Add(new ShellContent());
		var tabBar = new TabBar { Items = { tab } };
		var visibleTabs = ((IShellItemController)tabBar).GetItems();
		Assert.Same(tab, Assert.Single(visibleTabs));

		items.Clear();
		Assert.Empty(items);
		Assert.Empty(visibleTabs);
		Assert.Same(tab, Assert.Single(tabBar.Items));
		return (new WeakReference(tab), new WeakReference(tabBar), items);
	}

	[Fact]
	public async Task ShellSectionTracksVisibleItemsAfterClearAndCollection()
	{
		await InvokeOnMainThreadAsync(async () =>
		{
			var section = new ShellSection();
			var items = section.Items;
			items.Clear();
			await AssertionExtensions.Collect();

			var content = new ShellContent { IsVisible = false };
			items.Add(content);
			Assert.Same(section, content.Parent);
			Assert.Null(section.CurrentItem);

			content.IsVisible = true;
			Assert.Same(content, section.CurrentItem);

			content.IsVisible = false;
			Assert.Null(section.CurrentItem);

			items.Remove(content);
			Assert.Null(content.Parent);
			GC.KeepAlive(section);
		});
	}

	[Theory("Polygon and Polyline Points Replacement Does Not Leak Handler")]
	[InlineData(typeof(Polygon))]
	[InlineData(typeof(Polyline))]
	public async Task ShapeHandlerDoesNotLeakWhenPointsReplaced(Type type)
	{
		SetupBuilder();

		var result = await InvokeOnMainThreadAsync(() => CreateAndDisconnectShapeWithReplacedPoints(type));
		var rootedOriginalPoints = result.RootedOriginalPoints;

		// Keep the original collection rooted and fire its event; the broken implementation
		// still has the disconnected handler subscribed to this old collection.
		await InvokeOnMainThreadAsync(() => rootedOriginalPoints.Add(new Point(50, 50)));
		await AssertionExtensions.WaitForGC(result.ShapeReference, result.HandlerReference, result.PlatformViewReference);
		GC.KeepAlive(rootedOriginalPoints);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	ShapePointsLeakProbeResult CreateAndDisconnectShapeWithReplacedPoints(Type type)
	{
		var originalPoints = CreatePointCollection(0);
		var shape = CreateShapeWithPoints(type, originalPoints);
		var layout = new Grid();

		layout.Add(shape);
		CreateHandler<LayoutHandler>(layout);

		var handler = shape.Handler ?? throw new InvalidOperationException($"{type.Name} did not get a handler.");
		var platformView = handler.PlatformView ?? throw new InvalidOperationException($"{type.Name} handler did not get a platform view.");

		SetShapePoints(shape, CreatePointCollection(20));

		var result = new ShapePointsLeakProbeResult(
			new WeakReference(shape),
			new WeakReference(handler),
			new WeakReference(platformView),
			originalPoints);

		layout.Remove(shape);
		handler.DisconnectHandler();
		shape.Handler = null;

		return result;
	}

	static Shape CreateShapeWithPoints(Type type, PointCollection points)
	{
		if (type == typeof(Polygon))
		{
			return new Polygon
			{
				Points = points,
				WidthRequest = 120,
				HeightRequest = 90
			};
		}

		if (type == typeof(Polyline))
		{
			return new Polyline
			{
				Points = points,
				WidthRequest = 120,
				HeightRequest = 90
			};
		}

		throw new ArgumentException($"Unsupported shape type: {type}", nameof(type));
	}

	static void SetShapePoints(Shape shape, PointCollection points)
	{
		switch (shape)
		{
			case Polygon polygon:
				polygon.Points = points;
				break;
			case Polyline polyline:
				polyline.Points = points;
				break;
			default:
				throw new ArgumentException($"Unsupported shape: {shape.GetType().Name}", nameof(shape));
		}
	}

	static PointCollection CreatePointCollection(double offset)
	{
		return
		[
			new Point(10 + offset, 10),
			new Point(100 + offset, 20),
			new Point(75 + offset, 80),
			new Point(15 + offset, 70)
		];
	}

	sealed record ShapePointsLeakProbeResult(
		WeakReference ShapeReference,
		WeakReference HandlerReference,
		WeakReference PlatformViewReference,
		PointCollection RootedOriginalPoints);

#if IOS || MACCATALYST
	[Fact("TableView Source Replacement Unsubscribes Previous Source")]
	public async Task TableViewSourceReplacementUnsubscribesPreviousSource()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
#pragma warning disable CS0618 // Type or member is obsolete
			var tableView = new TableView(new TableRoot());
			var renderer = CreateHandler<TableViewRenderer>(tableView);
#pragma warning restore CS0618 // Type or member is obsolete
			var platformView = (UIKit.UITableView)((IElementHandler)renderer).PlatformView;
			var previousSource = platformView.Source;
			var initialSubscribers = GetModelChangedSubscribers(tableView);

			Assert.NotNull(previousSource);
			Assert.Single(initialSubscribers);
			previousSource.NumberOfSections(platformView);
			var previousSourceGestureCount = platformView.GestureRecognizers?.Length ?? 0;
#pragma warning disable CS0618 // Type or member is obsolete
			tableView.HasUnevenRows = true;
#pragma warning restore CS0618 // Type or member is obsolete

			var replacementSubscribers = GetModelChangedSubscribers(tableView);
			var replacementSource = platformView.Source;
			replacementSource.NumberOfSections(platformView);
			Assert.NotSame(previousSource, platformView.Source);
			Assert.Single(replacementSubscribers);
			Assert.NotSame(initialSubscribers[0].Target, replacementSubscribers[0].Target);
			Assert.Equal(previousSourceGestureCount, platformView.GestureRecognizers?.Length ?? 0);

			renderer.Dispose();
		});
	}

	[Fact("ContextActionsCell Disposal Unsubscribes Cell")]
	public async Task ContextActionsCellDisposalUnsubscribesCell()
	{
		await InvokeOnMainThreadAsync(() =>
		{
#pragma warning disable CS0618 // Type or member is obsolete
			var cell = new ViewCell();
			cell.ContextActions.Add(new MenuItem { Text = "Action" });
#pragma warning restore CS0618 // Type or member is obsolete
			using var tableView = new UIKit.UITableView();
			using var nativeCell = new CellTableViewCell(UIKit.UITableViewCellStyle.Default, "ContextActionsCellTest")
			{
				Cell = cell
			};
			var contextActionsCell = new ContextActionsCell();

			contextActionsCell.Update(tableView, cell, nativeCell);
			Assert.Contains(GetPropertyChangedSubscribers(cell), subscriber => ReferenceEquals(subscriber.Target, contextActionsCell));

			contextActionsCell.Dispose();
			Assert.DoesNotContain(GetPropertyChangedSubscribers(cell), subscriber => ReferenceEquals(subscriber.Target, contextActionsCell));
			Assert.Same(cell, ((Microsoft.Maui.Controls.Compatibility.INativeElementView)contextActionsCell).Element);
			contextActionsCell.SizeThatFits(new CoreGraphics.CGSize(100, 44));
		});
	}

	[Fact("Secondary Toolbar Item Disposal Unsubscribes After Custom View Replacement")]
	public async Task SecondaryToolbarItemDisposalUnsubscribesAfterCustomViewReplacement()
	{
		await InvokeOnMainThreadAsync(() =>
		{
			var item = new ToolbarItem
			{
				Order = ToolbarItemOrder.Secondary
			};
			var nativeItem = Microsoft.Maui.Controls.Compatibility.Platform.iOS.ToolbarItemExtensions.ToUIBarButtonItem(item);
			using var originalContent = Assert.IsAssignableFrom<UIKit.UIControl>(nativeItem.CustomView);
			using var replacementView = new UIKit.UIView();
			var activationCount = 0;
			item.Command = new Command(() => activationCount++);

			Assert.Contains(GetPropertyChangedSubscribers(item), subscriber => ReferenceEquals(subscriber.Target, nativeItem));
			originalContent.SendActionForControlEvents(UIKit.UIControlEvent.TouchUpInside);
			Assert.Equal(1, activationCount);

			nativeItem.CustomView = replacementView;
			item.Text = "Updated";
			item.IconImageSource = new FileImageSource();
			item.IsEnabled = false;
			Assert.True(originalContent.Enabled);
			Assert.Same(replacementView, nativeItem.CustomView);
			nativeItem.Dispose();

			Assert.DoesNotContain(GetPropertyChangedSubscribers(item), subscriber => ReferenceEquals(subscriber.Target, nativeItem));
			originalContent.SendActionForControlEvents(UIKit.UIControlEvent.TouchUpInside);
			Assert.Equal(1, activationCount);
		});
	}

	static Delegate[] GetModelChangedSubscribers(object tableView)
	{
#pragma warning disable CS0618 // Type or member is obsolete
		var eventField = typeof(TableView).GetField("ModelChanged", BindingFlags.Instance | BindingFlags.NonPublic);
#pragma warning restore CS0618 // Type or member is obsolete
		Assert.NotNull(eventField);
		return (eventField.GetValue(tableView) as MulticastDelegate)?.GetInvocationList() ?? [];
	}

	static Delegate[] GetPropertyChangedSubscribers(BindableObject bindable)
		=> bindable.GetPropertyChangedInvocationList();
#endif

	[Theory("CollectionView Header/Footer Doesn't Leak")]
	[InlineData(typeof(CollectionView))]
	public async Task CollectionViewHeaderFooterDoesntLeak([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type type)
	{
		SetupBuilder();

		WeakReference viewReference = null;
		WeakReference handlerReference = null;
		WeakReference controllerReference = null;

		var observable = new ObservableCollection<int> { 1 };
		var navPage = new NavigationPage(new ContentPage { Title = "Page 1" });

		await CreateHandlerAndAddToWindow(new Window(navPage), async () =>
		{
			var cv = (CollectionView)Activator.CreateInstance(type);
			cv.Footer = new VerticalStackLayout();
			cv.Header = new VerticalStackLayout();
			cv.ItemTemplate = new DataTemplate(() =>
			{
				var view = new Label
				{
				};
				view.SetBinding(Label.TextProperty, ".");
				return view;
			});
			cv.ItemsSource = observable;


			viewReference = new WeakReference(cv);
			handlerReference = new WeakReference(cv.Handler);


			await navPage.Navigation.PushAsync(new ContentPage
			{
				Content = cv
			});


#if IOS || MACCATALYST
			var collectionViewHandler = cv.Handler as CollectionViewHandler2;
			Assert.NotNull(collectionViewHandler);
			controllerReference = new WeakReference(collectionViewHandler.Controller);
			collectionViewHandler = null;
#else
			controllerReference = new WeakReference(new object());
#endif

			cv = null;

			await navPage.Navigation.PopAsync();
		});

		await AssertionExtensions.WaitForGC(viewReference, handlerReference, controllerReference);
	}

	[Theory("Gesture Does Not Leak")]
	[InlineData(typeof(DragGestureRecognizer))]
	[InlineData(typeof(DropGestureRecognizer))]
	[InlineData(typeof(PanGestureRecognizer))]
	[InlineData(typeof(PinchGestureRecognizer))]
	[InlineData(typeof(PointerGestureRecognizer))]
	[InlineData(typeof(SwipeGestureRecognizer))]
	[InlineData(typeof(TapGestureRecognizer))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(DragGestureRecognizer))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(DropGestureRecognizer))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(PanGestureRecognizer))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(PinchGestureRecognizer))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(PointerGestureRecognizer))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(SwipeGestureRecognizer))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(TapGestureRecognizer))]
	public async Task GestureDoesNotLeak([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type type)
	{
		SetupBuilder();

		WeakReference viewReference = null;
		WeakReference handlerReference = null;

		var observable = new ObservableCollection<int> { 1 };
		var navPage = new NavigationPage(new ContentPage { Title = "Page 1" });

		await CreateHandlerAndAddToWindow(new Window(navPage), async () =>
		{
			await navPage.Navigation.PushAsync(new ContentPage
			{
				Content = new CollectionView
				{
					ItemTemplate = new DataTemplate(() =>
					{
						var view = new Label
						{
							GestureRecognizers =
							{
								(GestureRecognizer)Activator.CreateInstance(type)
							}
						};
						view.SetBinding(Label.TextProperty, ".");

						viewReference = new WeakReference(view);
						handlerReference = new WeakReference(view.Handler);

						return view;
					}),
					ItemsSource = observable
				}
			});

			await navPage.Navigation.PopAsync();
		});

		await AssertionExtensions.WaitForGC(viewReference, handlerReference);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CollectionWaitKeepsRootedViewsAlive(bool useGenericReference)
	{
		SetupBuilder();
		var view = new Label { Text = "Intentionally rooted" };
		await CreateHandlerAsync<LabelHandler>(view);

		var alive = useGenericReference
			? await new WeakReference<object>(view).WaitForCollect()
			: await new WeakReference(view).WaitForCollect();

		Assert.True(alive);
		GC.KeepAlive(view);
	}

	// https://github.com/dotnet/maui/issues/35472
	// CarouselViewController2 leaked because the block-based NSNotificationCenter observer token was
	// discarded and the subsequent RemoveObserver(this,...) call targeted the wrong observer type.
#if IOS || MACCATALYST
	[Fact("CarouselViewController2 Controller Does Not Leak After Navigation Pop (Issue 35472)")]
	public async Task CarouselViewController2ControllerDoesNotLeakAfterNavigationPop()
	{
		SetupBuilder();

		WeakReference viewReference = null;
		WeakReference handlerReference = null;
		WeakReference controllerReference = null;

		var navPage = new NavigationPage(new ContentPage { Title = "Root" });

		await CreateHandlerAndAddToWindow(new Window(navPage), async () =>
		{
			var carousel = new CarouselView
			{
				ItemsSource = Enumerable.Range(1, 5).Select(static i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(static () => new Label
				{
					HorizontalTextAlignment = TextAlignment.Center,
					VerticalTextAlignment = TextAlignment.Center
				})
			};

			var page = new ContentPage { Content = carousel };
			await navPage.Navigation.PushAsync(page);

			// Allow the handler + controller to be fully created before capturing references.
			await Task.Delay(500);

			var handler = carousel.Handler as CarouselViewHandler2;
			Assert.NotNull(handler);

			viewReference = new WeakReference(carousel);
			handlerReference = new WeakReference(handler);
			controllerReference = new WeakReference(handler.Controller);

			// Null locals so they don't keep objects alive across the scope boundary.
			// page.Content still references carousel, so null page too.
			handler = null;
			carousel = null;
			page = null;

			await navPage.Navigation.PopAsync();
		});

		// Post the orientation notification to exercise the observer-removal path that was broken.
		// UIKit delivers it on the main thread, and its observers read UIKit state synchronously.
		await InvokeOnMainThreadAsync(() =>
			Foundation.NSNotificationCenter.DefaultCenter.PostNotificationName(
				UIKit.UIDevice.OrientationDidChangeNotification,
				UIKit.UIDevice.CurrentDevice));

		await AssertionExtensions.WaitForGC(viewReference, handlerReference, controllerReference);

		Assert.False(viewReference.IsAlive, "CarouselView should have been garbage collected");
		Assert.False(handlerReference.IsAlive, "CarouselViewHandler2 should have been garbage collected");
		Assert.False(controllerReference.IsAlive, "CarouselViewController2 should have been garbage collected (orientation observer was not properly removed before fix)");
	}
#endif

#if TESTS_FAILS_ON_WINDOWS //For more information, see: https://github.com/dotnet/maui/issues/35985
	[Theory("Cells Do Not Leak")]
#pragma warning disable CS0618 // Type or member is obsolete
	[InlineData(typeof(TextCell))]
#pragma warning restore CS0618 // Type or member is obsolete
#pragma warning disable CS0618 // Type or member is obsolete
	[InlineData(typeof(EntryCell))]
#pragma warning restore CS0618 // Type or member is obsolete
#pragma warning disable CS0618 // Type or member is obsolete
	[InlineData(typeof(ImageCell))]
#pragma warning restore CS0618 // Type or member is obsolete
#pragma warning disable CS0618 // Type or member is obsolete
	[InlineData(typeof(SwitchCell))]
#pragma warning restore CS0618 // Type or member is obsolete
#pragma warning disable CS0618 // Type or member is obsolete
	[InlineData(typeof(ViewCell))]
#pragma warning restore CS0618 // Type or member is obsolete
	public async Task CellsDoNotLeak([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type type)
	{
		SetupBuilder();

		var references = new List<WeakReference>();
		var observable = new ObservableCollection<int> { 1 };
		var navPage = new NavigationPage(new ContentPage { Title = "Page 1" });

		await CreateHandlerAndAddToWindow(new Window(navPage), async () =>
		{
#pragma warning disable CS0618 // Type or member is obsolete
			await navPage.Navigation.PushAsync(new ContentPage
			{
				Content = new ListView
				{
					ItemTemplate = new DataTemplate(() =>
					{
#pragma warning disable CS0618 // Type or member is obsolete
						var cell = (Cell)Activator.CreateInstance(type);
#pragma warning restore CS0618 // Type or member is obsolete
#pragma warning disable CS0618 // Type or member is obsolete
						if (cell is ViewCell viewCell)
						{
							viewCell.View = new Label();
						}
#pragma warning restore CS0618 // Type or member is obsolete
						references.Add(new(cell));
						return cell;
					}),
					ItemsSource = observable
				}
			});
#pragma warning restore CS0618 // Type or member is obsolete

			Assert.NotEmpty(references);
			foreach (var reference in references.ToArray())
			{
#pragma warning disable CS0618 // Type or member is obsolete
				if (reference.Target is Cell cell)
				{
					Assert.NotNull(cell.Handler);
					references.Add(new(cell.Handler));
					Assert.NotNull(cell.Handler.PlatformView);
					references.Add(new(cell.Handler.PlatformView));
				}
#pragma warning restore CS0618 // Type or member is obsolete
			}

			await navPage.Navigation.PopAsync();
		});

		await AssertionExtensions.WaitForGC(references.ToArray());
	}
#endif

	[Fact("BindableLayout Does Not Leak")]
	public async Task BindableLayoutDoesNotLeak()
	{
		SetupBuilder();

		var references = new List<WeakReference>();
		var observable = new ObservableCollection<object>
		{
			new { Name = "One" },
			new { Name = "Two" },
			new { Name = "Three" },
			new { Name = "Four" },
		};

		var layout = new VerticalStackLayout();

		{
			BindableLayout.SetItemsSource(layout, observable);
			BindableLayout.SetItemTemplate(layout, new DataTemplate(() =>
			{
				var radio = new RadioButton
				{
					ControlTemplate = new ControlTemplate(() =>
					{
						var radio = new RadioButton
						{
							ControlTemplate = new ControlTemplate(() =>
							{
								var ellipse = new Ellipse();
								references.Add(new(ellipse));

								return new HorizontalStackLayout
								{
									Children =
									{
										ellipse,
										new ContentPresenter(),
									}
								};
							})
						};
						radio.SetBinding(RadioButton.ContentProperty, "Name");
						return radio;
					})
				};
				radio.SetBinding(RadioButton.ContentProperty, "Name");
				return radio;
			}));
			var page = new ContentPage { Content = layout };
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(page), async _ =>
			{
				await OnLoadedAsync(page);
				BindableLayout.SetItemsSource(layout, new ObservableCollection<object>(observable.Take(2)));
				page.Content = null;
			});
		}

		// 4 Ellipses total: last 2 should not leak, first 2 should still be in the layout & alive
		Assert.Equal(4, references.Count);
		await AssertionExtensions.WaitForGC(references[2], references[3]);
	}

	[Fact("Window Does Not Leak")]
	public async Task WindowDoesNotLeak()
	{
		SetupBuilder();

		var references = await CreateWindowLeakReferencesAsync();

		await AssertionExtensions.WaitForGC([.. references]);
	}

	// Extracted into a non-inlineable method so the `window`/`page` locals aren't hoisted into the
	// caller's async state machine, which could keep them rooted past the WaitForGC await below.
	[MethodImpl(MethodImplOptions.NoInlining)]
	async Task<List<WeakReference>> CreateWindowLeakReferencesAsync()
	{
		var references = new List<WeakReference>();

		var page = new ContentPage();
		var window = new Window(page);
		await CreateHandlerAndAddToWindow(window, async () =>
		{
			await OnLoadedAsync(page);
			references.Add(new(window));
			references.Add(new(window.Handler));

			// NOTE: the PlatformView in this case remains alive in the test application:
			// Activity on Android, Microsoft.UI.Xaml.Window on Windows, etc.
			//references.Add(new(window.Handler.PlatformView));

			if (MauiContext.Services.GetService<IApplication>() is ApplicationStub app)
			{
				app.SetWindow(null);
			}
		});

		return references;
	}

#if IOS || MACCATALYST
	// Only the iOS window stub destroys the window when the test ends.
	[Fact("Destroyed Window With Initialized Overlay Does Not Leak")]
	public async Task DestroyedWindowWithInitializedOverlayDoesNotLeak()
	{
		SetupBuilder();

		var references = await CreateWindowWithInitializedOverlayReferencesAsync();

		await AssertionExtensions.WaitForGC([.. references]);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	async Task<List<WeakReference>> CreateWindowWithInitializedOverlayReferencesAsync()
	{
		var references = new List<WeakReference>();

		var page = new ContentPage();
		var window = new Window(page);
		await CreateHandlerAndAddToWindow(window, async () =>
		{
			await OnLoadedAsync(page);

			// WindowHandler initializes the overlay as it maps content, the stub doesn't (a no-op with diagnostics disabled).
			window.VisualDiagnosticsOverlay.Initialize();
			references.Add(new(window));
			references.Add(new(window.Handler));
			references.Add(new(window.VisualDiagnosticsOverlay));

			if (MauiContext.Services.GetService<IApplication>() is ApplicationStub app)
			{
				app.SetWindow(null);
			}
		});

		Assert.True(window.IsDestroyed);
		Assert.False(window.VisualDiagnosticsOverlay.IsPlatformViewInitialized);

		return references;
	}
#endif

	[Fact("VisualDiagnosticsOverlay Does Not Leak"
#if IOS || MACCATALYST
		, Skip = "Fails with 'MauiContext should have been set on parent.'"
#endif
	)]
	public async Task VisualDiagnosticsOverlayDoesNotLeak()
	{
		SetupBuilder();

		var window = new WindowStub();
		var overlay = new VisualDiagnosticsOverlay(window);
		var references = new List<WeakReference>();

		await InvokeOnMainThreadAsync(async () =>
		{
			var page = new ContentPage();
			window.Content = page;
			await CreateHandlerAsync(page);
			overlay.Initialize();
			references.Add(new(page));
			references.Add(new(page.Handler));
			references.Add(new(page.Handler.PlatformView));

			window.Content = null;
		});

		await AssertionExtensions.WaitForGC([.. references]);
	}

#if IOS
	[Fact]
	public async Task ResignFirstResponderTouchGestureRecognizer()
	{
		WeakReference viewReference = null;
		WeakReference recognizerReference = null;

		await InvokeOnMainThreadAsync(() =>
		{
			var view = new UIKit.UIView();
			var recognizer = new Platform.ResignFirstResponderTouchGestureRecognizer(view);
			view.AddGestureRecognizer(recognizer);
			viewReference = new(view);
			recognizerReference = new(recognizer);
		});

		await AssertionExtensions.WaitForGC(viewReference, recognizerReference);
	}
#endif

	[Fact]
	public async Task TweenersWillNotLeakDuringInfiniteAnimation()
	{
		SetupBuilder();
		WeakReference animationReference = null;
		WeakReference weak = null;

		var page = new NavigationPage(new ContentPage { Title = "Page 1" });


		await CreateHandlerAndAddToWindow(new Window(page), async () =>
		{
			var page2 = new AnimationPage(shouldCreateClosureAnimation: false);
			animationReference = new WeakReference(page2);
			await OnLoadedAsync(page);
			await page.Navigation.PushAsync(page2);
			await OnLoadedAsync(page2);
			weak = page2.Animation;
			await Task.Delay(2_000);
			await page2.Navigation.PopToRootAsync();
			await OnUnloadedAsync(page2);
			page2 = null;
		});

		Assert.True(AnimationExtensions.TweenersCounter <= 2);
	}

	[Fact]
	public async Task ShouldThrowTrueException()
	{
		var page = new ContentPage { Title = "Page 1" };

		await CreateHandlerAndAddToWindow(new Window(page), async () =>
		{
			await OnLoadedAsync(page);

		});

		await Assert.ThrowsAsync<TrueException>(async () => await AssertionExtensions.WaitForGC(new WeakReference(page)));

		GC.KeepAlive(page);
	}

	[Fact]
	public async Task ShouldPassAlways()
	{
		await AssertionExtensions.WaitForGC(new WeakReference(new object()));
	}

#if IOS || MACCATALYST
	// https://github.com/dotnet/maui/issues/34461
	[Fact("CollectionView Header Bound To Its Page Does Not Leak")]
	public async Task CollectionViewHeaderBoundToItsPageDoesNotLeak()
	{
		SetupBuilder();

		WeakReference pageReference = null;
		var navPage = new NavigationPage(new ContentPage { Title = "Page 1" });

		await CreateHandlerAndAddToWindow(new Window(navPage), async () =>
		{
			var page = new ContentPage
			{
				Content = new CollectionView
				{
					Header = new Label { Text = "Header" },
					ItemsSource = new[] { "One", "Two", "Three" },
				}
			};
			// The header inherits the page as its BindingContext, like a XAML page with BindingContext = this
			page.BindingContext = page;
			pageReference = new WeakReference(page);

			await navPage.Navigation.PushAsync(page);
			await navPage.Navigation.PopAsync();
		});

		await AssertionExtensions.WaitForGC(pageReference);
	}
#endif

#if IOS || MACCATALYST
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CollectionView2ReorderingDoesNotLeakAfterNavigationPop(bool canReorderItems)
	{
		SetupBuilder();

		var navPage = new NavigationPage(new ContentPage { Title = "Root" });
		await CreateHandlerAndAddToWindow<IWindowHandler>(new Window(navPage), async _ =>
		{
			var references = new List<WeakReference>();
			for (var visit = 0; visit < 5; visit++)
			{
				references.AddRange(await PushReorderableCollectionView(navPage, canReorderItems));
				await Task.Delay(700);
				await navPage.Navigation.PopAsync(animated: true);
				await Task.Delay(700);
			}

			await AssertionExtensions.WaitForGC(references.ToArray());
		}, timeOut: TimeSpan.FromSeconds(60));
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	async Task<WeakReference[]> PushReorderableCollectionView(NavigationPage navPage, bool canReorderItems)
	{
		var collectionView = new CollectionView
		{
			CanReorderItems = canReorderItems,
			ItemsSource = new ObservableCollection<string> { "One", "Two", "Three" },
			ItemTemplate = new DataTemplate(static () =>
			{
				var label = new Label { HeightRequest = 40 };
				label.SetBinding(Label.TextProperty, ".");
				return label;
			})
		};
		var page = new ContentPage { Content = collectionView };
		await navPage.Navigation.PushAsync(page, animated: true);
		await OnLoadedAsync(collectionView, TimeSpan.FromSeconds(10));
		await Task.Delay(300);

		var handler = Assert.IsType<CollectionViewHandler2>(collectionView.Handler);
		var controller = Assert.IsType<ReorderableItemsViewController2<ReorderableItemsView>>(handler.Controller);
		var nativeView = controller.CollectionView;
		Assert.NotNull(nativeView.CollectionViewLayout);
		Assert.NotNull(nativeView.Delegate);

		return
		[
			new(controller),
			new(nativeView),
			new(nativeView.CollectionViewLayout),
			new(nativeView.Delegate)
		];
	}
#endif
}

sealed class AnimationPage : ContentPage
{
	Button CounterBtn { get; } = new();

	public WeakReference Animation { get; private set; }

	bool _shouldCreateClosureAnimation;

	public AnimationPage(bool shouldCreateClosureAnimation) => _shouldCreateClosureAnimation = shouldCreateClosureAnimation;

	void CreateClosureAnimation()
	{
		var animation = new Animation(v =>
		{
			int r = new Random().Next();
			CounterBtn.Text = (r).ToString();
		}, 0, 0);
		Animation = new WeakReference(animation);
		animation.Commit(this, "animation", 16, 250, null, null, () => true);
	}

	void CreateNonClosureAnimatino()
	{
		var animation = new Animation(static v =>
		{
			int r = new Random().Next();
		}, 0, 0);
		Animation = new WeakReference(animation);
		animation.Commit(this, "animation", 16, 250, null, null, () => true);
	}

	protected override void OnAppearing()
	{
		if (_shouldCreateClosureAnimation)
			CreateClosureAnimation();
		else
			CreateNonClosureAnimatino();

	}
}
