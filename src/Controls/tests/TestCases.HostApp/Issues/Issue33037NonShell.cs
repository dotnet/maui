using LargeTitleDisplayMode = Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.LargeTitleDisplayMode;
using Microsoft.Maui.Layouts;
#if IOS
using Microsoft.Maui.Handlers;
using UIKit;
#endif
using NavigationPage = Microsoft.Maui.Controls.NavigationPage;

namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 33037, "iOS Large Title display disappears when scrolling in non-Shell NavigationPage", PlatformAffected.iOS, issueTestNumber: 1)]
public class Issue33037NonShell : NavigationPage
{
	public Issue33037NonShell() : base(new Issue33037MenuPage())
	{
		BarBackgroundColor = Colors.Transparent;
		Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.NavigationPage.SetPrefersLargeTitles(this, true);
	}
}

class Issue33037MenuPage : ContentPage
{
	public Issue33037MenuPage()
	{
		Title = "Large title scenarios";
		var grid = new Grid { Padding = 16, RowSpacing = 8, ColumnSpacing = 8 };
		grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
		grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
		string[] scenarios = [
			"Reporter", "Nested", "Table", "Explicit", "NestedExplicit", "Header", "Multiple", "Never", "Opaque", "Hidden", "Margin", "Dynamic", "Transfer", "MaximumHeight", "MaximumWrapperHeight", "RevealList", "NestedCompatibility", "SplitWrapper", "FullHeightWrappers", "CustomList", "Refresh", "UnownedRefresh",
#if IOS
			"AppScrollHost", "InsetScrollHost", "AppRegisteredList", "RemoveDuringInset", "NestedDynamic", "CustomInsetRefresh", "AppSafeAreaList",
			"RemoveDuringSize", "AppAlwaysList",
			"OptOutDuringSize", "AppScrollableAxesList", "AppAutomaticList", "CustomInsetRefreshEnd",
			"CustomScrollList", "AppChangesInset", "AppRemovesChangedInset", "KeepListAfterInsetChange",
			"TemplateRefresh", "ManagedRefresh", "TemplateSafeArea", "ReenterDuringSize",
			"PresenterRefresh",
			"PushDuringSize",
			"PresenterSafeArea", "RegistrationOffset", "NestedPresenterSafeArea", "AppSafeAreaListNever",
			"AppBottomInsetListNever", "AppLeftInsetListNever", "AppRightInsetListNever", "UncontainedInsetListNever",
			"AppTopInsetTableNever",
			"DirectPresenterSafeArea",
#endif
		];
		for (var i = 0; i < scenarios.Length; i++)
		{
			if (i % 2 == 0)
				grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

			var scenario = scenarios[i];
			var button = new Button { Text = scenario, AutomationId = scenario };
			button.Clicked += async (_, _) =>
			{
				var page = new Issue33037ListPage(scenario == "NestedCompatibility" ? "Nested" : scenario);
#if IOS
				var navigation = scenario == "NestedCompatibility"
					? new Issue33037CompatibilityNavigationPage(page)
					: new NavigationPage(page);
#else
				var navigation = new NavigationPage(page);
#endif
				navigation.BarBackgroundColor = Colors.Transparent;
				Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.NavigationPage.SetPrefersLargeTitles(navigation, true);
				if (scenario == "Opaque")
					Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.NavigationPage.SetIsNavigationBarTranslucent(navigation, false);
				await Navigation.PushModalAsync(navigation);
			};
			grid.Add(button, i % 2, i / 2);
		}
#if IOS
		Content = new ScrollView { AutomationId = "LargeTitleScenarios", Content = grid };
#else
		Content = grid;
#endif
	}
}

#pragma warning disable CS0618 // ListView, TableView and ViewCell reproduce the compatibility-control regression.
class Issue33037ListPage : ContentPage
{
	public Issue33037ListPage(string scenario)
	{
		Title = "Large Title Demo";
		BackgroundColor = Color.FromArgb("#F4F7FB");
		if (scenario == "Never")
			Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.Page.SetLargeTitleDisplay(this, LargeTitleDisplayMode.Never);
		if (scenario == "Hidden")
			NavigationPage.SetHasNavigationBar(this, false);

		View scroller;
		if (scenario is "Table" or "AppTopInsetTableNever")
		{
			var section = new TableSection();
			for (var i = 0; i < 30; i++)
				section.Add(new TextCell { Text = $"Item {i}" });
			TableView table;
#if IOS
			if (scenario == "AppTopInsetTableNever")
				table = new Issue33037ControllerTable();
			else
#endif
				table = new TableView();
			table.Root = new TableRoot { section };
			table.Intent = TableIntent.Menu;
			table.RowHeight = 50;
			scroller = table;
		}
		else
		{
			scroller = CreateList(scenario is "Nested" or "FullHeightWrappers" or "ManagedRefresh" or "AppScrollableAxesList" or "AppAutomaticList" or
				"TemplateSafeArea" or "PresenterSafeArea" or "NestedPresenterSafeArea" or "DirectPresenterSafeArea" ? 60 : 19);
#if IOS
			if (scenario is "CustomList" or "CustomScrollList")
				scroller = new Issue33037CustomList { UseScrollView = scenario == "CustomScrollList" };
			else if (scenario is "InsetScrollHost" or "RemoveDuringInset" or "RegistrationOffset")
				scroller = new Issue33037InsetProbeTable();
#endif
		}
		scroller.AutomationId = "Scroller";
		if (scenario == "Margin")
			scroller.Margin = new Thickness(0, 20, 0, 0);

		var close = new Button
		{
			AutomationId = "CloseScenario",
			Text = "Close",
			BackgroundColor = Color.FromArgb("#0A84FF"),
			TextColor = Colors.White,
			CornerRadius = 12,
			FontAttributes = FontAttributes.Bold,
			ZIndex = 1
		};
		close.Clicked += async (_, _) => await Navigation.PopModalAsync();

#if IOS
		if (scenario == "CustomScrollList" && scroller is Issue33037CustomList customList)
		{
			Content = CreateCustomScrollListLayout(customList, close);
			return;
		}

		if (scenario is "AppScrollHost" or "InsetScrollHost")
		{
			Content = CreateAppScrollHostLayout(scroller, close);
			return;
		}

		if (scenario is ("AppRegisteredList" or "AppChangesInset" or "AppRemovesChangedInset") && scroller is ListView registeredList)
		{
			Content = CreateAppRegisteredListLayout(registeredList, close,
				changeInset: scenario != "AppRegisteredList", remove: scenario == "AppRemovesChangedInset");
			return;
		}

		if (scenario == "KeepListAfterInsetChange" && scroller is ListView insetChangeList)
		{
			Content = CreateKeepListAfterInsetChangeLayout(insetChangeList, close);
			return;
		}

		if (scenario == "RemoveDuringInset" && scroller is Issue33037InsetProbeTable removedList)
		{
			Content = CreateRemoveDuringInsetLayout(removedList, close);
			return;
		}

		if (scenario == "RegistrationOffset" && scroller is Issue33037InsetProbeTable offsetList)
		{
			Content = CreateRegistrationOffsetLayout(offsetList, close);
			return;
		}

		if (scenario is ("RemoveDuringSize" or "OptOutDuringSize" or "ReenterDuringSize" or "PushDuringSize") && scroller is ListView resizedList)
		{
			Content = CreateChangeDuringSizeLayout(resizedList, close, scenario);
			return;
		}

		if (scenario == "UnownedRefresh" && scroller is ListView unownedList)
		{
			Content = CreateUnownedRefreshLayout(unownedList, close);
			return;
		}

		if (scenario == "CustomInsetRefresh" && scroller is ListView customInsetList)
		{
			Content = CreateCustomInsetRefreshLayout(customInsetList, close);
			return;
		}

		if (scenario == "CustomInsetRefreshEnd" && scroller is ListView customInsetEndList)
		{
			Content = CreateCustomInsetRefreshEndLayout(customInsetEndList, close);
			return;
		}

		if (scenario == "ManagedRefresh" && scroller is ListView managedRefreshList)
		{
			Content = CreateManagedRefreshLayout(managedRefreshList, close);
			return;
		}

		if (scenario is "AppSafeAreaList" or "AppAlwaysList" or "AppScrollableAxesList" or "AppAutomaticList" or "AppSafeAreaListNever" or
			"AppBottomInsetListNever" or "AppLeftInsetListNever" or "AppRightInsetListNever" or "UncontainedInsetListNever" or "AppTopInsetTableNever")
		{
			Content = CreateAppSafeAreaListLayout(scroller, close, scenario);
			return;
		}

		if (scenario == "NestedDynamic")
		{
			var wrapper = new Grid { Children = { scroller } };
			var root = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
			var toggle = CreateSafeAreaToggle(wrapper);
			root.Add(wrapper);
			root.Add(new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Children = { close, toggle } }, 0, 1);
			Content = root;
			return;
		}

		if (scenario is "TemplateSafeArea" or "PresenterSafeArea" or "NestedPresenterSafeArea" or "DirectPresenterSafeArea")
		{
			var grid = new Grid
			{
				SafeAreaEdges = SafeAreaEdges.Container,
				RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
			};
			var clear = new Button { Text = "Clear safe area", AutomationId = "ClearTemplateSafeArea" };
			clear.Clicked += async (_, _) =>
			{
				if (grid.Handler?.PlatformView is not UIView nativeGrid ||
					scroller.Handler?.PlatformView is not UITableView table ||
					Handler is not IPlatformViewHandler { ViewController.NavigationController.TopViewController: { } owner })
				{
					clear.Text = "Native list unavailable";
					return;
				}

				var initialInset = table.AdjustedContentInset.Top;
				var initialDistanceFromTop = (double)(table.ContentOffset.Y + initialInset);
				if (table.Dragging || table.Decelerating)
				{
					clear.Text = "List was still scrolling before clearing";
					return;
				}

				clear.IsEnabled = false;
				clear.Text = "Waiting for list registration";
				grid.ClearValue(Microsoft.Maui.Controls.Layout.SafeAreaEdgesProperty);
				for (var attempt = 0; attempt < 30 &&
					(owner.GetContentScrollView(NSDirectionalRectEdge.Top) != table ||
						table.ContentInsetAdjustmentBehavior != UIScrollViewContentInsetAdjustmentBehavior.Always ||
						table.AdjustedContentInset.Top <= initialInset);
					attempt++)
				{
					await Task.Delay(100);
				}

				var adjustedInset = table.AdjustedContentInset.Top;
				var distanceFromTop = (double)(table.ContentOffset.Y + adjustedInset);
				var registered = owner.GetContentScrollView(NSDirectionalRectEdge.Top) == table &&
					table.ContentInsetAdjustmentBehavior == UIScrollViewContentInsetAdjustmentBehavior.Always;
				if (registered && Math.Abs(initialDistanceFromTop) <= 2 && adjustedInset > 0 && Math.Abs(distanceFromTop) <= 2)
				{
					clear.Text = "List at adjusted top";
					return;
				}

				clear.Text = registered && initialDistanceFromTop > 100 && distanceFromTop > 100 && adjustedInset > initialInset
					? "List stayed scrolled"
					: $"Registered: {registered}; grid top inset: {nativeGrid.SafeAreaInsets.Top}; " +
						$"table Y: {table.ConvertRectToView(table.Bounds, nativeGrid).Y}; native safe area: {table.SafeAreaInsets.Top}; " +
						$"table inset: {initialInset} -> {adjustedInset}; distance from top: {initialDistanceFromTop} -> {distanceFromTop}";
			};
			grid.Add(scroller);
			grid.Add(new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Children = { close, clear } }, 0, 1);
			if (scenario == "DirectPresenterSafeArea")
			{
				ControlTemplate = new ControlTemplate(() =>
				{
					var presenter = new ContentPresenter();
					presenter.RemoveBinding(ContentPresenter.ContentProperty);
					presenter.Content = grid;
					return presenter;
				});
			}
			else if (scenario is "PresenterSafeArea" or "NestedPresenterSafeArea")
			{
				Content = grid;
				ControlTemplate = new ControlTemplate(() => scenario == "NestedPresenterSafeArea"
					? new Grid { SafeAreaEdges = SafeAreaEdges.None, Children = { new ContentPresenter() } }
					: new ContentPresenter());
			}
			else
				ControlTemplate = new ControlTemplate(() => grid);
			return;
		}
#endif

		if (scenario is ("Refresh" or "TemplateRefresh" or "PresenterRefresh") && scroller is ListView refreshList)
		{
			var templated = scenario is "TemplateRefresh" or "PresenterRefresh";
			var count = 0;
			var status = new Label { AutomationId = "RefreshCount", Text = "Refreshes: 0", VerticalOptions = LayoutOptions.Center };
			var finish = new Button { AutomationId = "FinishRefresh", Text = "Finish", IsEnabled = false };
			finish.Clicked += (_, _) =>
			{
				refreshList.EndRefresh();
				finish.IsEnabled = false;
			};
			refreshList.IsPullToRefreshEnabled = true;
			refreshList.RefreshCommand = new Command(() =>
			{
				status.Text = $"Refreshes: {++count}";
				finish.IsEnabled = true;
			});

			var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
			grid.Add(refreshList);
			var footer = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 12, Children = { close, status, finish } };
#if IOS
			footer.Add(CreateScrollSampleButton(refreshList));
			var travel = new Button { AutomationId = "RefreshInsetTravel", Text = "Sample forward scroll" };
			travel.Clicked += (_, _) =>
			{
				if (refreshList.Handler?.PlatformView is not UITableView { Source: { } source } table ||
					table.AdjustedContentInset.Top <= 30 || Math.Abs((double)(table.ContentOffset.Y + table.AdjustedContentInset.Top)) > 2)
				{
					travel.Text = "Expected the list at the resting inset";
					return;
				}

				var target = 20 - table.AdjustedContentInset.Top;
				var observed = false;
				void RecordScroll(object sender, ScrolledEventArgs args) =>
					observed |= Math.Abs(args.ScrollY - (20 - (double)table.ContentInset.Top)) < 1;

				// Drive the renderer's manual refresh threshold at a known forward offset.
				refreshList.Scrolled += RecordScroll;
				source.DraggingStarted(table);
				try
				{
					table.SetContentOffset(new CoreGraphics.CGPoint(table.ContentOffset.X, target), false);
					if (templated)
						source.Scrolled(table);
				}
				finally
				{
					refreshList.Scrolled -= RecordScroll;
					source.DraggingEnded(table, false);
				}
				travel.Text = observed && Math.Abs((double)(table.ContentOffset.Y - target)) < 1
					? "Scrolled within inset"
					: "Expected a forward scroll event within the inset";
				if (!templated)
					table.SetContentOffset(new CoreGraphics.CGPoint(table.ContentOffset.X, -table.AdjustedContentInset.Top), false);
			};
			var probes = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Children = { travel } };
			if (templated)
			{
				var pull = new Button { AutomationId = "TemplateRefreshPull", Text = "Sample pull" };
				pull.Clicked += (_, _) =>
				{
					if (refreshList.Handler?.PlatformView is not UITableView { Source: { } source } table ||
						table.AdjustedContentInset.Top <= 30)
					{
						pull.Text = "Expected an adjusted list";
						return;
					}

					// Drive the same manual drag callback as the forward sample, without Appium or UIKit
					// changing the starting position while the large title is still animating.
					source.DraggingStarted(table);
					try
					{
						var systemInset = table.AdjustedContentInset.Top - table.ContentInset.Top;
						table.SetContentOffset(new CoreGraphics.CGPoint(table.ContentOffset.X, -20 - systemInset), false);
						source.Scrolled(table);
					}
					finally
					{
						source.DraggingEnded(table, false);
					}
				};
				probes.Add(pull);
			}
			grid.Add(new VerticalStackLayout { Children = { footer, probes } }, 0, 1);
#else
			grid.Add(footer, 0, 1);
#endif
			if (scenario == "TemplateRefresh")
				ControlTemplate = new ControlTemplate(() => grid);
			else if (scenario == "PresenterRefresh")
			{
				Content = grid;
				ControlTemplate = new ControlTemplate(() => new ContentPresenter());
			}
			else
				Content = grid;
			return;
		}

		if (scenario is "SplitWrapper" or "FullHeightWrappers")
		{
			var fullHeight = scenario == "FullHeightWrappers";
			var wrapper = new Grid
			{
				RowSpacing = 0,
				RowDefinitions = { new RowDefinition(fullHeight ? GridLength.Auto : GridLength.Star), new RowDefinition(GridLength.Star) },
				Children = { scroller }
			};
			View branch = wrapper;
			if (fullHeight)
			{
				Grid.SetRowSpan(scroller, 2);
				wrapper.WidthRequest = 300;
				branch = new StackLayout { Orientation = StackOrientation.Horizontal, Children = { wrapper } };
			}
			var grid = new Grid
			{
				RowSpacing = 0,
				RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) },
				Children = { branch }
			};
			grid.Add(close, 0, 1);
			Content = grid;
			return;
		}

		if (scenario is "MaximumHeight" or "MaximumWrapperHeight")
		{
			View capped = scenario == "MaximumWrapperHeight" ? new Grid { Children = { scroller } } : scroller;
			capped.MaximumHeightRequest = 240;
			var grid = new Grid
			{
				ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
				RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
			};
			grid.Add(capped);
			grid.Add(new Label { Text = "Center", AutomationId = "CellCenter", VerticalOptions = LayoutOptions.Center }, 1, 0);
			grid.Add(close, 0, 1);
			Grid.SetColumnSpan(close, 2);
			Content = grid;
			return;
		}

		if (scenario == "Multiple")
		{
			var second = CreateList(19);
			second.AutomationId = "SecondScroller";
			var grid = new Grid
			{
				ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
				RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
			};
			grid.Add(scroller);
			grid.Add(second, 1, 0);
			grid.Add(new Label
			{
				Text = "Safe row",
				AutomationId = "SafeRowTop",
				HorizontalOptions = LayoutOptions.End,
				VerticalOptions = LayoutOptions.Start,
				InputTransparent = true
			}, 1, 0);
			grid.Add(close, 0, 1);
			Grid.SetColumnSpan(close, 2);
			Content = grid;
			return;
		}

		var content = new AbsoluteLayout();
		AbsoluteLayout.SetLayoutFlags(scroller, AbsoluteLayoutFlags.All);
		AbsoluteLayout.SetLayoutBounds(scroller, new Rect(0, 0, 1, 1));
		content.Add(scroller);
		AbsoluteLayout.SetLayoutFlags(close, AbsoluteLayoutFlags.PositionProportional);
		AbsoluteLayout.SetLayoutBounds(close, new Rect(0.5, 1, 200, 40));
		content.Add(close);

		if (scenario == "Nested")
		{
			content.Remove(close);
			var cover = new Button { Text = "Cover", AutomationId = "Cover" };
#if IOS
			cover.Clicked += (_, _) =>
			{
				if (Handler is IPlatformViewHandler { ViewController: { } controller })
					controller.PresentViewController(new Issue33037CoverController { ModalPresentationStyle = UIModalPresentationStyle.FullScreen }, true, null);
			};
#endif
			var footer = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 12, Children = { cover, close } };
			var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
			grid.Add(content);
			grid.Add(footer, 0, 1);
			Content = grid;
		}
		else if (scenario == "Header")
		{
			content.Remove(close);
			var grid = new Grid
			{
				RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
			};
			grid.Add(new Label { Text = "Fixed header", HeightRequest = 60, AutomationId = "Header" });
			grid.Add(content, 0, 1);
			grid.Add(close, 0, 2);
			Content = grid;
		}
		else if (scenario == "NestedExplicit")
		{
			content.Remove(close);
			content.SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container);
			var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
			grid.Add(content);
			grid.Add(close, 0, 1);
			Content = grid;
		}
		else
		{
			if (scenario == "Explicit")
				content.SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container);
			if (scenario == "RevealList")
			{
				scroller.Opacity = 0;
				var reveal = new Button { Text = "Reveal list", AutomationId = "RevealScroller", ZIndex = 1 };
				reveal.Clicked += (_, _) => scroller.Opacity = 1;
				AbsoluteLayout.SetLayoutFlags(reveal, AbsoluteLayoutFlags.PositionProportional);
				AbsoluteLayout.SetLayoutBounds(reveal, new Rect(0.5, 0.85, 200, 44));
				content.Add(reveal);
			}
			if (scenario == "Dynamic")
			{
				var toggle = CreateSafeAreaToggle(content);
				AbsoluteLayout.SetLayoutFlags(toggle, AbsoluteLayoutFlags.PositionProportional);
				AbsoluteLayout.SetLayoutBounds(toggle, new Rect(0.5, 0.85, 260, 44));
				content.Add(toggle);
			}
			if (scenario == "Transfer")
			{
				var transfer = new Button { Text = "Transfer list", AutomationId = "TransferList" };
				transfer.Clicked += async (_, _) =>
				{
					content.Remove(scroller);
					await Navigation.PushAsync(new ContentPage
					{
						Title = "Transferred list",
						Content = new Grid { Children = { scroller } }
					});
				};
				AbsoluteLayout.SetLayoutFlags(transfer, AbsoluteLayoutFlags.PositionProportional);
				AbsoluteLayout.SetLayoutBounds(transfer, new Rect(0.5, 0.85, 240, 44));
				content.Add(transfer);
			}
			Content = content;
		}
	}

	static Button CreateSafeAreaToggle(Microsoft.Maui.Controls.Layout layout)
	{
		var toggle = new Button { Text = "Toggle explicit safe area", AutomationId = "ToggleSafeArea" };
		var explicitSafeArea = false;
		toggle.Clicked += (_, _) =>
		{
			explicitSafeArea = !explicitSafeArea;
			if (explicitSafeArea)
				layout.SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container);
			else
				layout.ClearValue(Microsoft.Maui.Controls.Layout.SafeAreaEdgesProperty);
		};
		return toggle;
	}

#if IOS
	Grid CreateCustomScrollListLayout(Issue33037CustomList list, Button close)
	{
		var sample = new Button { Text = "Sample scroll", AutomationId = "SampleCustomScroll" };
		sample.Clicked += (_, _) =>
		{
			if (list.Handler is not Issue33037CustomListHandler { PlatformView: UIScrollView scroll } handler ||
				Handler is not IPlatformViewHandler { ViewController.NavigationController.TopViewController: { } owner })
			{
				sample.Text = "Custom scroll view unavailable";
				return;
			}

			if (scroll.ContentInsetAdjustmentBehavior != UIScrollViewContentInsetAdjustmentBehavior.Never ||
				owner.GetContentScrollView(NSDirectionalRectEdge.Top) == scroll)
			{
				sample.Text = "Custom handler was delegated";
				return;
			}

			ScrolledEventArgs reported = null;
			void RecordScroll(object sender, ScrolledEventArgs args) => reported = args;

			scroll.ContentSize = new CoreGraphics.CGSize(scroll.Bounds.Width, scroll.Bounds.Height + 100);
			scroll.SetContentOffset(new CoreGraphics.CGPoint(0, 12), false);
			list.Scrolled += RecordScroll;
			handler.ReportNativeScroll(scroll);
			list.Scrolled -= RecordScroll;

			sample.Text = scroll.ContentOffset.Y == 12 && reported is { ScrollX: 0, ScrollY: 12 }
				? "Preserved custom coordinates"
				: "Custom coordinates changed";
		};

		var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
		grid.Add(list);
		grid.Add(new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Children = { close, sample } }, 0, 1);
		return grid;
	}

	Grid CreateAppRegisteredListLayout(ListView list, Button close, bool changeInset, bool remove)
	{
		list.IsVisible = false;
		var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
		var register = new Button { Text = "Register", AutomationId = "RegisterList" };
		var optOut = new Button { Text = remove ? "Remove" : "Opt out", AutomationId = "OptOutOfDelegation" };
		var check = new Button { Text = "Check", AutomationId = "CheckScrollHost" };
		var status = new Label { AutomationId = "RegisteredListStatus", HorizontalTextAlignment = TextAlignment.Center };
		register.Clicked += (_, _) =>
		{
			if (Handler is not IPlatformViewHandler { ViewController.NavigationController.TopViewController: { } owner } ||
				list.Handler?.PlatformView is not UIScrollView nativeList)
			{
				status.Text = "Native list unavailable";
				return;
			}

			nativeList.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Never;
			owner.SetContentScrollView(nativeList, NSDirectionalRectEdge.Top);
			if (owner.GetContentScrollView(NSDirectionalRectEdge.Top) != nativeList)
			{
				status.Text = "List registration failed";
				return;
			}

			status.Text = "List registered";
			register.IsEnabled = false;
			list.IsVisible = true;
		};
		optOut.Clicked += (_, _) =>
		{
			if (changeInset)
			{
				if (list.Handler?.PlatformView is not UIScrollView nativeList)
				{
					status.Text = "Native list unavailable";
					return;
				}

				nativeList.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.ScrollableAxes;
				if (remove)
				{
					status.Text = grid.Remove(list) && nativeList.Handle != IntPtr.Zero
						? nativeList.ContentInsetAdjustmentBehavior.ToString()
						: "Native list unavailable after removal";
					return;
				}
			}

			grid.SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container);
		};
		check.Clicked += (_, _) =>
		{
			status.Text = Handler is IPlatformViewHandler { ViewController.NavigationController.TopViewController: { } owner } &&
				list.Handler?.PlatformView is UIScrollView nativeList &&
				owner.GetContentScrollView(NSDirectionalRectEdge.Top) == nativeList
					? nativeList.ContentInsetAdjustmentBehavior.ToString()
					: "List not selected";
		};
		grid.Add(list);
		var actions = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Children = { close, register, optOut, check } };
		grid.Add(new VerticalStackLayout { Children = { actions, status } }, 0, 1);
		return grid;
	}

	Grid CreateKeepListAfterInsetChangeLayout(ListView list, Button close)
	{
		var wrapper = new Grid { Children = { list } };
		var grid = new Issue33037ArrangeProbeGrid
		{
			RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) },
			Children = { wrapper }
		};
		var change = new Button { AutomationId = "ChangeListInsetMode", Text = "Disable native inset" };
		var status = new Label { AutomationId = "InsetModeStatus" };
		UITableView originalTable = null;
		var pass = 0;
		change.Clicked += (_, _) =>
		{
			if (Handler is not IPlatformViewHandler { ViewController.NavigationController.TopViewController: { } owner } ||
				grid.Handler?.PlatformView is not UIView root || root.SafeAreaInsets.Top <= 1 ||
				list.Handler?.PlatformView is not UITableView table || table.ContentInset.Top != 0)
			{
				status.Text = "Expected a native list with no custom top inset";
				return;
			}

			if (pass == 0)
			{
				if (owner.GetContentScrollView(NSDirectionalRectEdge.Top) != table ||
					table.ContentInsetAdjustmentBehavior != UIScrollViewContentInsetAdjustmentBehavior.Always)
				{
					status.Text = "Expected delegated list before the inset change";
					return;
				}

				originalTable = table;
				table.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Never;
				table.SetContentOffset(CoreGraphics.CGPoint.Empty, false);
				change.Text = "Arrange again";
			}
			else if (!ReferenceEquals(table, originalTable))
			{
				status.Text = "Expected the same native table after the inset change";
				return;
			}

			var currentPass = ++pass;
			var restore = currentPass == 3;
			if (currentPass == 2)
				change.Text = "Restore native inset";
			else if (restore)
			{
				table.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Always;
				change.IsEnabled = false;
			}

			status.Text = $"Waiting for layout {currentPass}";
			grid.AfterArrange = () =>
			{
				if (restore)
				{
					var registered = ReferenceEquals(list.Handler?.PlatformView, originalTable) &&
						table.ContentInsetAdjustmentBehavior == UIScrollViewContentInsetAdjustmentBehavior.Always &&
						owner.GetContentScrollView(NSDirectionalRectEdge.Top) == originalTable;
					Dispatcher.Dispatch(() => status.Text = registered ? "List registered again" : "List not registered again");
					return;
				}

				var safe = table.ContentInsetAdjustmentBehavior == UIScrollViewContentInsetAdjustmentBehavior.Never &&
					owner.GetContentScrollView(NSDirectionalRectEdge.Top) != table &&
					wrapper.Y >= root.SafeAreaInsets.Top - 1;
				Dispatcher.Dispatch(() => status.Text = safe ? $"Safe layout {currentPass}" : $"Unsafe layout {currentPass}");
			};
			root.SetNeedsLayout();
		};
		grid.Add(new VerticalStackLayout
		{
			Children = { new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Children = { close, change } }, status }
		}, 0, 1);
		return grid;
	}

	Grid CreateAppScrollHostLayout(View list, Button close)
	{
		var probe = list as Issue33037InsetProbeTable;
		list.IsVisible = false;
		var scroll = new ScrollView { Content = new Label { Text = "App scroller", HeightRequest = 1200 } };
		var showList = new Button { Text = "Show list", AutomationId = "ShowList" };
		var select = new Button { Text = "Select app", AutomationId = "SelectAppScroller" };
		var check = new Button { Text = "Check", AutomationId = "CheckScrollHost" };
		var selectedDuringInsetChange = false;
		showList.Clicked += (_, _) =>
		{
			if (probe is not null)
			{
				probe.InsetChanged += OnInsetChange;
				showList.IsEnabled = false;
			}

			list.IsVisible = true;
		};

		void OnInsetChange()
		{
			if (Handler is not IPlatformViewHandler { ViewController.NavigationController.TopViewController: { } owner } ||
				scroll.Handler?.PlatformView is not UIScrollView appScroll ||
				owner.GetContentScrollView(NSDirectionalRectEdge.Top) is not null)
				return;

			probe.InsetChanged -= OnInsetChange;
			owner.SetContentScrollView(appScroll, NSDirectionalRectEdge.Top);
			selectedDuringInsetChange = true;
		}

		select.Clicked += (_, _) =>
		{
			if (Handler is IPlatformViewHandler { ViewController.NavigationController.TopViewController: { } owner } &&
				scroll.Handler?.PlatformView is UIScrollView nativeScroll)
				owner.SetContentScrollView(nativeScroll, NSDirectionalRectEdge.Top);

			list.IsVisible = false;
		};
		check.Clicked += (_, _) =>
		{
			var result = "Not selected";
			if (Handler is IPlatformViewHandler { ViewController.NavigationController.TopViewController: { } owner } &&
				owner.GetContentScrollView(NSDirectionalRectEdge.Top) is { } selected)
			{
				if (scroll.Handler?.PlatformView is UIScrollView appScroll && selected == appScroll)
					result = "App selected";
				else if (list.Handler?.PlatformView is UIScrollView listScroll && selected == listScroll)
					result = "List selected";
			}
			check.Text = probe is not null && !selectedDuringInsetChange ? "No registration inset callback" : result;
		};

		var grid = new Grid
		{
			ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
			RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
		};
		grid.Add(list);
		grid.Add(scroll, 1, 0);
		if (probe is not null)
		{
			grid.Add(new Label { Text = "Safe row", AutomationId = "SafeRowTop", VerticalOptions = LayoutOptions.Start, InputTransparent = true }, 1, 0);
		}
		var footer = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Children = { close, showList } };
		if (probe is null)
			footer.Add(select);
		footer.Add(check);
		grid.Add(footer, 0, 1);
		Grid.SetColumnSpan(footer, 2);
		return grid;
	}

	Grid CreateRemoveDuringInsetLayout(Issue33037InsetProbeTable list, Button close)
	{
		list.IsVisible = false;
		var grid = new Issue33037ArrangeProbeGrid
		{
			RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
		};
		var showList = new Button { Text = "Show list", AutomationId = "ShowList" };
		var status = new Label { Text = "Waiting for inset callback", AutomationId = "InsetRemovalStatus" };
		showList.Clicked += (_, _) =>
		{
			showList.IsEnabled = false;
			list.InsetChanged += OnInsetChange;
			list.IsVisible = true;
		};

		void OnInsetChange()
		{
			list.InsetChanged -= OnInsetChange;
			if (Handler is not IPlatformViewHandler { ViewController.NavigationController.TopViewController: { } owner } ||
				list.Handler?.PlatformView is not UIScrollView nativeList ||
				owner.GetContentScrollView(NSDirectionalRectEdge.Top) is not null)
			{
				status.Text = "Unexpected scroll host before removal";
				return;
			}

			if (!grid.Remove(list) || list.Parent is not null)
			{
				status.Text = "List removal failed";
				return;
			}

			// Observe the interrupted arrange before a later UIKit layout can change the selection.
			grid.AfterArrange = () =>
			{
				var result = owner.GetContentScrollView(NSDirectionalRectEdge.Top) == nativeList
					? "Removed list was registered"
					: "Removed list was not registered";
				Dispatcher.Dispatch(() => status.Text = result);
			};
		}

		grid.Add(list);
		var actions = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Children = { close, showList } };
		grid.Add(new VerticalStackLayout { Children = { actions, status } }, 0, 1);
		return grid;
	}

	Grid CreateRegistrationOffsetLayout(Issue33037InsetProbeTable list, Button close)
	{
		const double requestedY = 17;
		var grid = new Grid
		{
			SafeAreaEdges = SafeAreaEdges.Container,
			RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) },
			Children = { list }
		};
		var sample = new Button { AutomationId = "SampleRegistrationOffset", Text = "Sample offset" };
		sample.Clicked += (_, _) =>
		{
			if (grid.Handler?.PlatformView is not UIView nativeGrid ||
				list.Handler?.PlatformView is not UIScrollView scroll ||
				Handler is not IPlatformViewHandler { ViewController.NavigationController.TopViewController: { } owner })
			{
				sample.Text = "Native scroll host unavailable";
				return;
			}

			scroll.ContentSize = new CoreGraphics.CGSize(scroll.Bounds.Width, scroll.Bounds.Height + 600);
			scroll.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Never;
			nativeGrid.LayoutIfNeeded();
			var initialInset = scroll.AdjustedContentInset.Top;
			scroll.SetContentOffset(new CoreGraphics.CGPoint(scroll.ContentOffset.X, -initialInset), false);
			if (Math.Abs((double)(scroll.ContentOffset.Y + initialInset)) > 1 || scroll.Dragging || scroll.Decelerating)
			{
				sample.Text = "Expected an initially resting scroller";
				return;
			}

			// Deliver Scrolled inline even when UIKit's inset adjustment leaves the offset unchanged.
			void OnInsetChanged() => list.ReportNativeScroll(scroll);

			double? requestedDistance = null;
			void OnScrolled(object sender, ScrolledEventArgs args)
			{
				if (requestedDistance is not null)
					return;

				requestedDistance = requestedY + (double)scroll.AdjustedContentInset.Top;
				scroll.SetContentOffset(new CoreGraphics.CGPoint(scroll.ContentOffset.X, requestedY), false);
			}

			list.InsetChanged += OnInsetChanged;
			list.Scrolled += OnScrolled;
			try
			{
				grid.ClearValue(Microsoft.Maui.Controls.Layout.SafeAreaEdgesProperty);
				nativeGrid.LayoutIfNeeded();
			}
			finally
			{
				list.Scrolled -= OnScrolled;
				list.InsetChanged -= OnInsetChanged;
			}

			// UIKit may collapse the title when the subscriber scrolls; compare the visible content position.
			var distance = (double)(scroll.ContentOffset.Y + scroll.AdjustedContentInset.Top);
			sample.Text = requestedDistance is double requested && scroll.AdjustedContentInset.Top > initialInset &&
				owner.GetContentScrollView(NSDirectionalRectEdge.Top) == scroll &&
				Math.Abs(distance - requested) <= 1
				? "Requested offset survived"
				: $"Requested distance: {requestedDistance}; actual: {distance}; inset: {initialInset} -> {scroll.AdjustedContentInset.Top}";
		};
		grid.Add(new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Children = { close, sample } }, 0, 1);
		return grid;
	}

	Grid CreateChangeDuringSizeLayout(ListView list, Button close, string scenario)
	{
		var wrapper = new Grid { IsVisible = false, Children = { list } };
		var root = new Issue33037ArrangeProbeGrid
		{
			RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
		};
		var show = new Button { Text = "Show list", AutomationId = "ShowList" };
		var status = new Label { Text = "Waiting for stretched wrapper", AutomationId = "SizeRemovalStatus" };
		show.Clicked += (_, _) =>
		{
			show.IsEnabled = false;
			wrapper.IsVisible = true;
		};
		wrapper.SizeChanged += OnWrapperSizeChanged;
		root.Add(wrapper);
		root.Add(new VerticalStackLayout
		{
			Children = { new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Children = { close, show } }, status }
		}, 0, 1);
		return root;

		async void OnWrapperSizeChanged(object sender, EventArgs args)
		{
			if (!wrapper.IsVisible || wrapper.Height <= 0 || wrapper.Y > 1 ||
				root.Handler?.PlatformView is not UIView nativeRoot || nativeRoot.SafeAreaInsets.Top <= 1)
				return;

			wrapper.SizeChanged -= OnWrapperSizeChanged;
			if (Handler is not IPlatformViewHandler { ViewController: { NavigationController.TopViewController: { } owner } pageController } ||
				list.Handler is not IPlatformViewHandler { ViewController: UITableViewController controller, PlatformView: UITableView table } ||
				controller.ParentViewController is not null || owner.GetContentScrollView(NSDirectionalRectEdge.Top) == table)
			{
				status.Text = "Expected an unregistered list during arrange";
				return;
			}

			if (scenario == "ReenterDuringSize")
			{
				// Enter with the same safe bounds, bypassing the outer arrange probe.
				root.CrossPlatformArrange(root.ArrangeBounds);
				if (controller.ParentViewController != pageController || owner.GetContentScrollView(NSDirectionalRectEdge.Top) != table)
				{
					Dispatcher.Dispatch(() => status.Text = "Nested arrange did not register the list");
					return;
				}

				root.AfterArrange = () =>
				{
					var registered = controller.ParentViewController == pageController &&
						owner.GetContentScrollView(NSDirectionalRectEdge.Top) == table &&
						table.ContentInsetAdjustmentBehavior == UIScrollViewContentInsetAdjustmentBehavior.Always;
					Dispatcher.Dispatch(() => status.Text = registered ? "List stayed registered" : "Outer arrange reset registration");
				};
				return;
			}

			if (scenario == "PushDuringSize")
			{
				var result = new Label { AutomationId = "PushDuringSizeStatus", Text = "Waiting for outgoing arrange" };
				var dismiss = new Button { AutomationId = "CloseScenario", Text = "Close" };
				var next = new ContentPage
				{
					Title = "Pushed during arrange",
					Content = new VerticalStackLayout { Children = { result, dismiss } }
				};
				dismiss.Clicked += async (_, _) => await next.Navigation.PopModalAsync();
				var navigation = pageController.NavigationController;
				var push = Navigation.PushAsync(next, animated: false);
				if (navigation.TopViewController is not { } incoming || incoming == owner ||
					incoming.GetContentScrollView(NSDirectionalRectEdge.Top) is not null)
				{
					result.Text = "Expected a new top controller without a scroll host";
				}
				else
				{
					root.AfterArrange = () =>
					{
						var rejected = incoming.GetContentScrollView(NSDirectionalRectEdge.Top) != table &&
							controller.ParentViewController is null;
						Dispatcher.Dispatch(() => result.Text = rejected
							? "Outgoing list was not registered" : "Outgoing list was registered");
					};
				}
				await push;
				return;
			}

			if (scenario == "OptOutDuringSize")
				wrapper.SafeAreaEdges = SafeAreaEdges.Container;
			else if (!wrapper.Remove(list) || list.Parent is not null)
			{
				status.Text = "Could not remove list during arrange";
				return;
			}

			root.AfterArrange = () =>
			{
				var registered = controller.ParentViewController is not null || owner.GetContentScrollView(NSDirectionalRectEdge.Top) == table;
				Dispatcher.Dispatch(() => status.Text = registered ? "List was registered" : "List was not registered");
			};
		}
	}

	static Button CreateScrollSampleButton(ListView list)
	{
		var sample = new Button { AutomationId = "SampleScroll", Text = "Scroll" };
		sample.Clicked += (_, _) =>
		{
			if (list.Handler?.PlatformView is not UITableView table ||
				table.AdjustedContentInset.Top - table.ContentInset.Top <= 30)
			{
				sample.Text = "Missing top inset";
				return;
			}

			table.ContentInset = new UIEdgeInsets(8, 8, 0, 0);
			var offset = new CoreGraphics.CGPoint(-8, 20 - table.AdjustedContentInset.Top);
			ScrolledEventArgs reported = null;
			void RecordScroll(object sender, ScrolledEventArgs args)
			{
				if (Math.Abs((double)(table.ContentOffset.Y - offset.Y)) < 0.5)
					reported = args;
			}

			table.SetContentOffset(new CoreGraphics.CGPoint(offset.X, offset.Y - 20), false);
			list.Scrolled += RecordScroll;
			table.SetContentOffset(offset, false);
			list.Scrolled -= RecordScroll;
			sample.Text = reported is not null
				? FormattableString.Invariant($"{reported.ScrollX:F2}, {reported.ScrollY:F2}")
				: "No scroll event";
		};
		return sample;
	}

	Grid CreateCustomInsetRefreshLayout(ListView list, Button close)
	{
		list.IsPullToRefreshEnabled = true;
		var refreshes = 0;
		list.RefreshCommand = new Command(() => refreshes++);
		var sample = new Button { AutomationId = "SampleCustomInsetRefresh", Text = "Sample drags" };
		sample.Clicked += (_, _) =>
		{
			if (list.Handler?.PlatformView is not UITableView { Source: { } source } table ||
				table.ContentInsetAdjustmentBehavior != UIScrollViewContentInsetAdjustmentBehavior.Always ||
				Handler is not IPlatformViewHandler { ViewController.NavigationController.TopViewController: { } owner } ||
				owner.GetContentScrollView(NSDirectionalRectEdge.Top) != table)
			{
				sample.Text = "List was not delegated";
				return;
			}

			table.ContentInset = new UIEdgeInsets(-40, 0, 0, 0);
			if (!SampleDrag(20))
			{
				sample.Text = "Shallow pull offset not reached";
				return;
			}
			var shallow = refreshes;
			if (shallow == 0 && !SampleDrag(-20))
			{
				sample.Text = "Deep pull offset not reached";
				return;
			}
			sample.Text = $"Shallow: {shallow}; deep: {refreshes - shallow}";

			bool SampleDrag(double legacyOffset)
			{
				var systemInset = table.AdjustedContentInset.Top - table.ContentInset.Top;
				if (table.ContentInset.Top != -40 || systemInset <= 30)
					return false;

				var y = legacyOffset - systemInset;
				table.SetContentOffset(new CoreGraphics.CGPoint(table.ContentOffset.X, y), false);
				var actual = table.ContentOffset.Y + table.AdjustedContentInset.Top - table.ContentInset.Top;
				if (Math.Abs((double)actual - legacyOffset) > 1)
					return false;

				// Drive the manual threshold without also triggering UIKit's refresh gesture.
				source.DraggingStarted(table);
				try
				{
					source.Scrolled(table);
				}
				finally
				{
					source.DraggingEnded(table, false);
				}
				return true;
			}
		};
		var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
		grid.Add(list);
		grid.Add(new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Children = { close, sample } }, 0, 1);
		return grid;
	}

	Grid CreateManagedRefreshLayout(ListView list, Button close)
	{
		var status = new Label { AutomationId = "ManagedRefreshStatus", Text = "Ready" };
		var start = new Button { AutomationId = "StartManagedRefresh", Text = "Start" };
		var finish = new Button { AutomationId = "FinishManagedRefresh", Text = "Finish", IsEnabled = false };
		var quick = new Button { AutomationId = "QuickManagedRefresh", Text = "Quick" };
		var initialInset = 0d;
		var checkForLateScroll = false;
		list.IsPullToRefreshEnabled = true;

		start.Clicked += (_, _) =>
		{
			if (list.Handler is not IPlatformViewHandler
				{
					ViewController: UITableViewController { RefreshControl: { } refresh },
					PlatformView: UITableView { ContentInsetAdjustmentBehavior: UIScrollViewContentInsetAdjustmentBehavior.Always } table
				} || table.ContentInset.Top != 0 || table.AdjustedContentInset.Top <= 30 || refresh.Refreshing)
			{
				status.Text = "Expected an idle delegated list";
				return;
			}

			initialInset = (double)table.AdjustedContentInset.Top;
			start.IsEnabled = false;
			list.BeginRefresh();
			WaitFor(() => list.IsRefreshing && refresh.Refreshing, started =>
			{
				finish.IsEnabled = started;
				status.Text = started ? "Refreshing" : "Refresh did not start";
			});
		};
		finish.Clicked += (_, _) =>
		{
			if (list.Handler is not IPlatformViewHandler
				{
					ViewController: UITableViewController { RefreshControl: { } refresh },
					PlatformView: UITableView { ContentInsetAdjustmentBehavior: UIScrollViewContentInsetAdjustmentBehavior.Always } table
				} || !list.IsRefreshing)
			{
				status.Text = "Expected an active delegated list";
				return;
			}

			finish.IsEnabled = false;
			WaitFor(() => Math.Abs((double)(table.AdjustedContentInset.Top - table.ContentInset.Top) - initialInset) > 2, insetChanged =>
			{
				if (!insetChanged || !list.IsRefreshing)
				{
					status.Text = "Expected the active list inset to change";
					return;
				}

				list.EndRefresh();
				WaitFor(() => !list.IsRefreshing && !refresh.Refreshing && table.ContentInset.Top == 0 &&
					Math.Abs((double)(table.ContentOffset.Y + table.AdjustedContentInset.Top)) <= 2,
					settled => status.Text = settled ? "Rested at the new inset" : "Refresh did not settle at the new inset");
			});
		};
		quick.Clicked += (_, _) =>
		{
			if (list.Handler is not IPlatformViewHandler
				{
					ViewController: UITableViewController { RefreshControl: { } refresh },
					PlatformView: UITableView { ContentInsetAdjustmentBehavior: UIScrollViewContentInsetAdjustmentBehavior.Always } table
				} || refresh.Refreshing || table.AdjustedContentInset.Top <= 30)
			{
				status.Text = "Expected an idle delegated list";
				return;
			}

			var commands = 0;
			var endedBeforeNativeStart = false;
			var probe = checkForLateScroll;
			var offsetBeforeRefresh = (double)table.ContentOffset.Y;
			if (probe && (table.Dragging || table.Decelerating || offsetBeforeRefresh + table.AdjustedContentInset.Top <= 100))
			{
				status.Text = "Expected a settled, scrolled list";
				return;
			}

			checkForLateScroll = true;
			status.Text = "Waiting for cancelled startup";
			quick.IsEnabled = false;
			list.RefreshCommand = new Command(() =>
			{
				commands++;
				endedBeforeNativeStart = list.IsRefreshing && !refresh.Refreshing;
				list.EndRefresh();
			});
			list.BeginRefresh();
			list.RefreshCommand = null;
			Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(750), () =>
			{
				quick.IsEnabled = true;
				var target = probe ? offsetBeforeRefresh : -(double)table.AdjustedContentInset.Top;
				status.Text = commands == 1 && endedBeforeNativeStart && !list.IsRefreshing && !refresh.Refreshing &&
					Math.Abs((double)table.ContentOffset.Y - target) <= 2
					? (probe ? "No deferred scroll" : "Inactive at rest")
					: $"Cancelled startup changed the list: expected Y {target}, actual Y {table.ContentOffset.Y}";
			});
		};

		var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
		grid.Add(list);
		grid.Add(new VerticalStackLayout
		{
			Children = { new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Children = { close, start, finish, quick } }, status }
		}, 0, 1);
		return grid;

		void WaitFor(Func<bool> condition, Action<bool> completed, int remaining = 30)
		{
			if (condition())
				completed(true);
			else if (remaining == 0)
				completed(false);
			else
				Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), () => WaitFor(condition, completed, remaining - 1));
		}
	}

	Grid CreateCustomInsetRefreshEndLayout(ListView list, Button close)
	{
		const int appInset = 40;
		var initialInsetApplied = false;
		list.IsPullToRefreshEnabled = true;
		list.HandlerChanged += (_, _) =>
		{
			if (list.Handler?.PlatformView is UITableView table)
			{
				table.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Never;
				table.ContentInset = new UIEdgeInsets(appInset, 0, 0, 0);
				initialInsetApplied = true;
			}
		};
		var status = new Label { AutomationId = "CustomInsetRefreshOffset" };
		var complete = new Button { AutomationId = "CompleteCustomInsetRefresh", Text = "Finish refresh" };
		complete.Clicked += (_, _) =>
		{
			if (!initialInsetApplied || list.Handler is not IPlatformViewHandler
				{
					ViewController: UITableViewController { RefreshControl: { } refresh },
					PlatformView: UITableView table
				} ||
				Handler is not IPlatformViewHandler { ViewController.NavigationController.TopViewController: { } owner } ||
				owner.GetContentScrollView(NSDirectionalRectEdge.Top) != table ||
				table.ContentInsetAdjustmentBehavior != UIScrollViewContentInsetAdjustmentBehavior.Always ||
				table.ContentInset.Top != appInset || table.AdjustedContentInset.Top - table.ContentInset.Top <= 30)
			{
				status.Text = "Expected a delegated list with its custom top inset";
				return;
			}

			// Sample the renderer's completion scroll before UIKit performs another layout.
			UIView.PerformWithoutAnimation(() =>
			{
				refresh.BeginRefreshing();
				list.BeginRefresh();
				if (!list.IsRefreshing || !refresh.Refreshing)
				{
					status.Text = "Refresh did not start";
					return;
				}

				var systemInset = table.AdjustedContentInset.Top - table.ContentInset.Top;
				table.SetContentOffset(new CoreGraphics.CGPoint(table.ContentOffset.X, 20 - systemInset), false);
				double? reportedY = null;
				void RecordScroll(object sender, ScrolledEventArgs args) => reportedY = args.ScrollY;

				list.Scrolled += RecordScroll;
				try
				{
					list.EndRefresh();
				}
				finally
				{
					list.Scrolled -= RecordScroll;
				}

				status.Text = list.IsRefreshing || refresh.Refreshing
					? "Refresh did not end"
					: reportedY is double y
						? FormattableString.Invariant($"Refresh scroll Y: {y:F2}")
						: "No completion scroll event";
			});
		};

		var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
		grid.Add(list);
		grid.Add(new VerticalStackLayout
		{
			Children = { new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Children = { close, complete } }, status }
		}, 0, 1);
		return grid;
	}

	Grid CreateAppSafeAreaListLayout(View list, Button close, string scenario)
	{
		var behavior = scenario switch
		{
			"AppScrollableAxesList" => UIScrollViewContentInsetAdjustmentBehavior.ScrollableAxes,
			"AppAutomaticList" => UIScrollViewContentInsetAdjustmentBehavior.Automatic,
			"AppSafeAreaList" or "AppAlwaysList" => UIScrollViewContentInsetAdjustmentBehavior.Always,
			_ => UIScrollViewContentInsetAdjustmentBehavior.Never
		};
		var usesNativeAdjustment = behavior != UIScrollViewContentInsetAdjustmentBehavior.Never;
		var overlapsBar = scenario is "AppAlwaysList" or "AppScrollableAxesList" or "AppAutomaticList";
		var contain = scenario != "UncontainedInsetListNever";
		var additionalInsets = scenario switch
		{
			"AppBottomInsetListNever" => new UIEdgeInsets(0, 0, 40, 0),
			"AppLeftInsetListNever" => new UIEdgeInsets(0, 40, 0, 0),
			"AppRightInsetListNever" => new UIEdgeInsets(0, 0, 0, 40),
			_ => overlapsBar ? UIEdgeInsets.Zero : new UIEdgeInsets(40, 0, 0, 0)
		};
		var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
		grid.SafeAreaEdges = usesNativeAdjustment ? SafeAreaEdges.None : SafeAreaEdges.Container;
		if (!overlapsBar)
			list.IsVisible = false;

		var show = new Button { AutomationId = "ShowAppSafeAreaList", Text = "Show list" };
		var sample = new Button { AutomationId = "SampleAppSafeAreaScroll", Text = "Sample scroll", IsEnabled = false };
		show.Clicked += (_, _) =>
		{
			if (grid.Handler?.PlatformView is not UIView nativeGrid ||
				Handler is not IPlatformViewHandler { ViewController: { NavigationController.TopViewController: { } owner } pageController } ||
				list.Handler is not IPlatformViewHandler
				{
					ViewController: UITableViewController { ParentViewController: null } controller,
					PlatformView: UITableView table
				})
			{
				show.Text = "Native list unavailable";
				return;
			}

			if (contain)
			{
				pageController.AddChildViewController(controller);
				controller.DidMoveToParentViewController(pageController);
			}
			controller.AdditionalSafeAreaInsets = additionalInsets;
			table.ContentInsetAdjustmentBehavior = behavior;
			owner.SetContentScrollView(table, NSDirectionalRectEdge.Top);
			if (!overlapsBar)
				list.IsVisible = true;
			LayoutNativeTable(owner, nativeGrid, table);

			grid.ClearValue(Microsoft.Maui.Controls.Layout.SafeAreaEdgesProperty);
			LayoutNativeTable(owner, nativeGrid, table);
			sample.IsEnabled = true;
			show.IsEnabled = false;
			show.Text = "List ready";
		};
		sample.Clicked += (_, _) =>
		{
			if (list.Handler is not IPlatformViewHandler
				{
					ViewController: UITableViewController controller,
					PlatformView: UITableView table
				} ||
				table.ContentInsetAdjustmentBehavior != behavior ||
				controller.AdditionalSafeAreaInsets != additionalInsets ||
				(controller.ParentViewController is not null) != contain ||
				Handler is not IPlatformViewHandler { ViewController.NavigationController.TopViewController: { } owner } ||
				owner.GetContentScrollView(NSDirectionalRectEdge.Top) != table)
			{
				sample.Text = "App scroll host or its inset was lost";
				return;
			}

			if (Content.Handler?.PlatformView is not UIView root ||
				root.SafeAreaInsets.Top <= 1 || Math.Abs(list.Y - (double)root.SafeAreaInsets.Top) > 1)
			{
				sample.Text = "List did not keep its safe-area bounds";
				return;
			}

			if (behavior == UIScrollViewContentInsetAdjustmentBehavior.Never)
			{
				sample.Text = table.AdjustedContentInset == UIEdgeInsets.Zero && table.ContentInset == UIEdgeInsets.Zero
					? "Preserved disabled adjustment"
					: $"Unexpected inset: {table.AdjustedContentInset}";
				return;
			}

			if (list is not ListView managedList || table.Source is not { } source)
			{
				sample.Text = "Native list source unavailable";
				return;
			}

			var offset = table.ContentOffset;
			try
			{
				grid.SafeAreaEdges = SafeAreaEdges.None;
				AddNativeTopInset(controller);
				LayoutNativeTable(owner, root, table);
				if (table.SafeAreaInsets.Top == 0)
				{
					InstallContainedTable(table);
					LayoutNativeTable(owner, root, table);
				}
				if (table.AdjustedContentInset.Top - table.ContentInset.Top <= 30)
				{
					sample.Text = $"App list has no UIKit inset (table: {table.SafeAreaInsets.Top}, parent: {table.Superview?.SafeAreaInsets.Top})";
					return;
				}

				table.SetContentOffset(new CoreGraphics.CGPoint(0, 20 - table.AdjustedContentInset.Top), false);
				var nativeOffset = table.ContentOffset;
				ScrolledEventArgs reported = null;
				void RecordScroll(object sender, ScrolledEventArgs args) => reported = args;
				managedList.Scrolled += RecordScroll;
				try
				{
					source.Scrolled(table);
				}
				finally
				{
					managedList.Scrolled -= RecordScroll;
				}
				sample.Text = nativeOffset.Y < -10 && reported is not null &&
					Math.Abs(reported.ScrollX - (double)nativeOffset.X) < 0.5 &&
					Math.Abs(reported.ScrollY - (double)nativeOffset.Y) < 0.5
					? "Preserved native offset"
					: $"Native Y: {nativeOffset.Y}; reported Y: {reported?.ScrollY}";
			}
			finally
			{
				controller.AdditionalSafeAreaInsets = additionalInsets;
				grid.ClearValue(Microsoft.Maui.Controls.Layout.SafeAreaEdgesProperty);
				LayoutNativeTable(owner, root, table);
				table.SetContentOffset(offset, false);
			}
		};
		grid.Add(list);
		grid.Add(new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Children = { close, show, sample } }, 0, 1);
		return grid;
	}

	Grid CreateUnownedRefreshLayout(ListView list, Button close)
	{
		// Keep the navigation page's legacy large-title refresh path without letting
		// UIKit move the probe offset to expand or collapse this page's title.
		Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.Page.SetLargeTitleDisplay(this, LargeTitleDisplayMode.Never);
		var grid = new Grid
		{
			// Overlap the native safe area without opting in to MAUI's scroll-host registration.
			SafeAreaEdges = SafeAreaEdges.None,
			RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
		};
		list.IsPullToRefreshEnabled = true;
		var refreshes = 0;
		list.RefreshCommand = new Command(() => refreshes++);
		var sample = new Button { AutomationId = "SampleUnownedRefreshDrag", Text = "Sample drag" };
		sample.Clicked += (_, _) =>
		{
			if (list.Handler is not IPlatformViewHandler
				{
					ViewController: UITableViewController { ParentViewController: null } controller,
					PlatformView: UITableView { Source: { } source } table
				} ||
				grid.Handler?.PlatformView is not UIView nativeGrid ||
				Handler is not IPlatformViewHandler { ViewController: { NavigationController.TopViewController: { } owner } pageController })
			{
				sample.Text = "Expected an unowned native list";
				return;
			}

			var previousBehavior = table.ContentInsetAdjustmentBehavior;
			var previousContentInset = table.ContentInset;
			try
			{
				table.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Always;
				table.ContentInset = new UIEdgeInsets(40, 0, 0, 0);
				WithUnregisteredTableInset(owner, pageController, controller, nativeGrid, table, () =>
				{
					var systemInset = table.AdjustedContentInset.Top - table.ContentInset.Top;
					// Sample halfway between the raw and inset-adjusted refresh thresholds.
					table.SetContentOffset(new CoreGraphics.CGPoint(table.ContentOffset.X, -10 - systemInset / 2), false);
					if (owner.GetContentScrollView(NSDirectionalRectEdge.Top) == table)
					{
						sample.Text = "List was registered";
						return;
					}

					var offset = table.ContentOffset.Y;
					systemInset = table.AdjustedContentInset.Top - table.ContentInset.Top;
					if (table.ContentInsetAdjustmentBehavior != UIScrollViewContentInsetAdjustmentBehavior.Always ||
						systemInset <= 0 || offset >= -10 || offset + systemInset <= -10)
					{
						sample.Text = $"System inset did not distinguish thresholds (offset: {offset}, system inset: {systemInset})";
						return;
					}

					// Exercise the renderer's manual threshold without also triggering UIKit's own refresh gesture.
					source.DraggingStarted(table);
					try
					{
						source.Scrolled(table);
					}
					finally
					{
						source.DraggingEnded(table, false);
					}
					sample.Text = $"Refreshes: {refreshes}";
				});
			}
			finally
			{
				table.ContentInsetAdjustmentBehavior = previousBehavior;
				table.ContentInset = previousContentInset;
			}
		};
		var status = new Label { AutomationId = "RefreshOffset", VerticalOptions = LayoutOptions.Center };
		var complete = new Button { AutomationId = "CompleteUnownedRefresh", Text = "Refresh" };
		complete.Clicked += (_, _) =>
		{
			if (list.Handler is not IPlatformViewHandler
				{
					ViewController: UITableViewController { ParentViewController: null, RefreshControl: { } refresh } controller,
					PlatformView: UITableView { Source: { } source } table
				} ||
				grid.Handler?.PlatformView is not UIView nativeGrid ||
				Handler is not IPlatformViewHandler { ViewController: { NavigationController.TopViewController: { } owner } pageController })
			{
				status.Text = "Expected an unowned native refresh control";
				return;
			}

			var previousBehavior = table.ContentInsetAdjustmentBehavior;
			var previousContentInset = table.ContentInset;
			try
			{
				table.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Always;
				// Read the renderer's completion offset before a later UIKit layout can change it.
				WithUnregisteredTableInset(owner, pageController, controller, nativeGrid, table, () => UIView.PerformWithoutAnimation(() =>
				{
					refresh.BeginRefreshing();
					list.BeginRefresh();
					table.ContentInset = new UIEdgeInsets(40, 0, 0, 0);
					table.SetContentOffset(new CoreGraphics.CGPoint(table.ContentOffset.X, 20), false);
					var nativeY = (double)table.ContentOffset.Y;
					double? reportedY = null;
					void RecordScroll(object sender, ScrolledEventArgs args) => reportedY = args.ScrollY;

					list.Scrolled += RecordScroll;
					try
					{
						source.Scrolled(table);
					}
					finally
					{
						list.Scrolled -= RecordScroll;
					}
					if (reportedY != nativeY)
					{
						status.Text = $"Expected an unadjusted scroll event (native Y: {nativeY}, reported Y: {reportedY})";
						return;
					}

					if (table.ContentInsetAdjustmentBehavior != UIScrollViewContentInsetAdjustmentBehavior.Always ||
						table.ContentInset.Top != 40 || table.AdjustedContentInset.Top - table.ContentInset.Top <= 2 ||
						owner.GetContentScrollView(NSDirectionalRectEdge.Top) == table ||
						!list.IsRefreshing || !refresh.Refreshing || nativeY == -1)
					{
						status.Text = $"Expected an active, unregistered refresh (app inset: {table.ContentInset.Top}, " +
							$"adjusted inset: {table.AdjustedContentInset.Top}, managed: {list.IsRefreshing}, native: {refresh.Refreshing}, Y: {nativeY})";
						return;
					}

					list.EndRefresh();
					status.Text = list.IsRefreshing || refresh.Refreshing
						? "Refresh did not end"
						: FormattableString.Invariant($"Refresh offset: {(double)table.ContentOffset.Y:F2}");
				}));
			}
			finally
			{
				table.ContentInsetAdjustmentBehavior = previousBehavior;
				table.ContentInset = previousContentInset;
			}
		};

		grid.Add(list);
		grid.Add(new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 12, Children = { close, complete, sample, status } }, 0, 1);
		return grid;
	}

	static void WithUnregisteredTableInset(UIViewController owner, UIViewController page, UITableViewController controller,
		UIView grid, UITableView table, Action sample)
	{
		var offset = table.ContentOffset;
		var additionalInsets = controller.AdditionalSafeAreaInsets;
		page.AddChildViewController(controller);
		try
		{
			AddNativeTopInset(controller);
			InstallContainedTable(table);
			controller.DidMoveToParentViewController(page);
			LayoutNativeTable(owner, grid, table);
			sample();
		}
		finally
		{
			controller.AdditionalSafeAreaInsets = additionalInsets;
			controller.WillMoveToParentViewController(null);
			controller.RemoveFromParentViewController();
			LayoutNativeTable(owner, grid, table);
			table.SetContentOffset(offset, false);
		}
	}

	static void InstallContainedTable(UITableView table)
	{
		var parent = table.Superview;
		table.RemoveFromSuperview();
		parent.AddSubview(table);
	}

	static void AddNativeTopInset(UITableViewController controller)
	{
		var insets = controller.AdditionalSafeAreaInsets;
		controller.AdditionalSafeAreaInsets = new UIEdgeInsets(insets.Top + 40, insets.Left, insets.Bottom, insets.Right);
		controller.TableView.SetNeedsLayout();
	}

	static void LayoutNativeTable(UIViewController owner, UIView grid, UITableView table)
	{
		owner.View.LayoutIfNeeded();
		grid.LayoutIfNeeded();
		table.Superview?.LayoutIfNeeded();
		table.LayoutIfNeeded();
	}
#endif

	static ListView CreateList(int count)
	{
		var items = new string[count];
		for (var i = 0; i < count; i++)
			items[i] = $"Item {i}";
		return new ListView
		{
			RowHeight = 50,
			SeparatorColor = Color.FromArgb("#D5DBE3"),
			BackgroundColor = Colors.White,
			ItemsSource = items,
			ItemTemplate = new DataTemplate(() =>
			{
				var label = new Label { Padding = new Thickness(20, 0), TextColor = Color.FromArgb("#1D2733"), VerticalTextAlignment = TextAlignment.Center };
				label.SetBinding(Label.TextProperty, ".");
				return new ViewCell { View = label };
			})
		};
	}
}
#if IOS
sealed class Issue33037ArrangeProbeGrid : Grid, ICrossPlatformLayout
{
	public Action AfterArrange { get; set; }
	public Rect ArrangeBounds { get; private set; }

	Size ICrossPlatformLayout.CrossPlatformArrange(Rect bounds)
	{
		ArrangeBounds = bounds;
		var size = base.CrossPlatformArrange(bounds);
		var afterArrange = AfterArrange;
		AfterArrange = null;
		afterArrange?.Invoke();
		return size;
	}
}

sealed class Issue33037CustomList : ListView
{
	public bool UseScrollView { get; init; }
}

sealed class Issue33037ControllerTable : TableView
{
}

sealed class Issue33037ControllerTableRenderer : Microsoft.Maui.Controls.Handlers.Compatibility.TableViewRenderer
{
	UITableViewController _controller;

	public override UIViewController ViewController => _controller;

	protected override UITableView CreateNativeControl()
	{
		_controller = new UITableViewController(GetTableViewStyle(Element.Intent));
		return _controller.TableView;
	}
}

sealed class Issue33037InsetProbeTable : TableView
{
	public event Action InsetChanged;
	public event EventHandler<ScrolledEventArgs> Scrolled;

	public void SendInsetChanged() => InsetChanged?.Invoke();

	public void ReportNativeScroll(UIScrollView scroll) =>
		Scrolled?.Invoke(this, new ScrolledEventArgs(scroll.ContentOffset.X, scroll.ContentOffset.Y));
}

sealed class Issue33037InsetCallbackScrollView(Issue33037InsetProbeTable table) : UIScrollView
{
	readonly WeakReference<Issue33037InsetProbeTable> _table = new(table);

	public override UIScrollViewContentInsetAdjustmentBehavior ContentInsetAdjustmentBehavior
	{
		get => base.ContentInsetAdjustmentBehavior;
		set
		{
			base.ContentInsetAdjustmentBehavior = value;
			// Exercise the callback inline, even when UIKit doesn't change the content offset.
			if (value == UIScrollViewContentInsetAdjustmentBehavior.Always && _table.TryGetTarget(out var target))
				target.SendInsetChanged();
		}
	}
}

sealed class Issue33037InsetProbeTableHandler() : ViewHandler<Issue33037InsetProbeTable, UIScrollView>(ViewMapper)
{
	protected override UIScrollView CreatePlatformView() => new Issue33037InsetCallbackScrollView(VirtualView)
	{
		IsAccessibilityElement = true,
		AccessibilityLabel = "Inset probe",
		BackgroundColor = UIColor.SystemGray
	};
}

sealed class Issue33037CustomListHandler() : ViewHandler<Issue33037CustomList, UIView>(ViewMapper)
{
	public void ReportNativeScroll(UIScrollView scroll) =>
		VirtualView.SendScrolled(new ScrolledEventArgs(scroll.ContentOffset.X, scroll.ContentOffset.Y));

	protected override UIView CreatePlatformView()
	{
		UIView view = VirtualView.UseScrollView
			? new UIScrollView { ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Never }
			: new UIView();
		view.IsAccessibilityElement = true;
		view.AccessibilityLabel = "Custom list container";
		view.BackgroundColor = UIColor.SystemGray;
		return view;
	}
}
#endif
#pragma warning restore CS0618

#if IOS
sealed class Issue33037CompatibilityNavigationPage(Page root) : NavigationPage(root)
{
}

sealed class Issue33037CoverController : UIViewController
{
	UIButton _dismiss;

	public override void ViewDidLoad()
	{
		base.ViewDidLoad();
		View.BackgroundColor = UIColor.SystemBackground;
		_dismiss = UIButton.FromType(UIButtonType.System);
		_dismiss.SetTitle("Dismiss cover", UIControlState.Normal);
		_dismiss.AccessibilityIdentifier = "DismissCover";
		_dismiss.TranslatesAutoresizingMaskIntoConstraints = false;
		_dismiss.TouchUpInside += DismissCover;
		View.AddSubview(_dismiss);
		NSLayoutConstraint.ActivateConstraints(
		[
			_dismiss.CenterXAnchor.ConstraintEqualTo(View.CenterXAnchor),
			_dismiss.CenterYAnchor.ConstraintEqualTo(View.CenterYAnchor),
			_dismiss.WidthAnchor.ConstraintEqualTo(200),
			_dismiss.HeightAnchor.ConstraintEqualTo(50)
		]);
	}

	void DismissCover(object sender, EventArgs args) => DismissViewController(true, null);

	protected override void Dispose(bool disposing)
	{
		if (disposing && _dismiss is not null)
		{
			_dismiss.TouchUpInside -= DismissCover;
			_dismiss.Dispose();
			_dismiss = null;
		}
		base.Dispose(disposing);
	}
}
#endif
