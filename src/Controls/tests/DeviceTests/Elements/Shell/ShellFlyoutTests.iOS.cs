using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using CoreGraphics;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Shell)]
	public partial class ShellTests
	{
#if IOS
		[Theory]
		[InlineData("Items", true)]
		[InlineData("FlyoutContent", true)]
		[InlineData("FlyoutContentTemplate", true)]
		[InlineData("Items", false)]
		[InlineData("FlyoutContent", false)]
		[InlineData("FlyoutContentTemplate", false)]
		public async Task FlyoutContentSizeCategoryChangeRefreshesFonts(string contentType, bool categoryChanged)
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<FlyoutFontTrackingLabel, FlyoutFontTrackingLabelHandler>()));

			var labels = new List<FlyoutFontTrackingLabel>();

			View CreateContent(string name)
			{
				var scaled = new FlyoutFontTrackingLabel { Text = name, FontSize = 20 };
				var unscaled = new FlyoutFontTrackingLabel
				{
					Text = $"{name} without scaling",
					FontSize = 20,
					FontAutoScalingEnabled = false
				};
				labels.Add(scaled);
				labels.Add(unscaled);

				return new VerticalStackLayout
				{
					new Controls.ContentView
					{
						Content = new VerticalStackLayout { scaled, unscaled }
					}
				};
			}

			await RunShellTest(shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
				shell.FlyoutHeader = CreateContent("Header");
				shell.FlyoutFooter = CreateContent("Footer");

				if (contentType == "Items")
				{
					for (var i = 0; i < 2; i++)
					{
						var item = new FlyoutItem { Title = $"Item {i}", Items = { new ContentPage() } };
						Shell.SetItemTemplate(item, new DataTemplate(() => CreateContent(item.Title)));
						shell.Items.Add(item);
					}
				}
				else if (contentType == "FlyoutContent")
				{
					shell.FlyoutContent = CreateContent("Content");
				}
				else
				{
					shell.FlyoutContentTemplate = new DataTemplate(() => CreateContent("Templated content"));
				}
			},
			async shell =>
			{
				var renderer = (ShellRenderer)shell.Handler;
				await OpenFlyout(renderer);
				await AssertionExtensions.AssertEventually(() => labels.Count == (contentType == "Items" ? 8 : 6));

				foreach (var label in labels)
					await OnFrameSetToNotEmpty(label);

				shell.FlyoutIsPresented = false;
				var flyout = GetFlyoutPlatformView(renderer);
				await AssertionExtensions.AssertEventually(() => flyout.Frame.X < 0);

				var snapshots = labels.Select(label =>
				{
					var handler = Assert.IsType<FlyoutFontTrackingLabelHandler>(label.Handler);
					return (Label: label, Handler: handler, FontSize: handler.PlatformView.Font.PointSize,
						FontUpdates: handler.FontUpdateCount, MeasureInvalidations: label.MeasureInvalidationCount);
				}).ToArray();

				// Seed stale native fonts without changing managed properties or the device's settings.
				using var staleFont = UIFont.SystemFontOfSize(1);
				foreach (var snapshot in snapshots)
				{
					if (snapshot.Label.FontAutoScalingEnabled)
						snapshot.Handler.PlatformView.Font = staleFont;
				}

				var contentRenderer = renderer.ViewController.ChildViewControllers
					.OfType<ShellFlyoutContentRenderer>().Single();
				using var smallTraits = UITraitCollection.Create(UIContentSizeCategory.ExtraSmall);
				using var largeTraits = UITraitCollection.Create(UIContentSizeCategory.ExtraExtraExtraLarge);
				var previousTraits = categoryChanged
					? (contentRenderer.TraitCollection.PreferredContentSizeCategory == smallTraits.PreferredContentSizeCategory
						? largeTraits : smallTraits)
					: contentRenderer.TraitCollection;

#pragma warning disable CA1422 // Intentionally exercise the legacy callback, including when the fix's override is absent.
				contentRenderer.TraitCollectionDidChange(previousTraits);
#pragma warning restore CA1422

				foreach (var snapshot in snapshots)
				{
					if (categoryChanged && snapshot.Label.FontAutoScalingEnabled)
					{
						Assert.True(snapshot.Handler.FontUpdateCount > snapshot.FontUpdates, snapshot.Label.Text);
						Assert.True(snapshot.Label.MeasureInvalidationCount > snapshot.MeasureInvalidations, snapshot.Label.Text);
						Assert.Equal(snapshot.FontSize, snapshot.Handler.PlatformView.Font.PointSize);
					}
					else
					{
						Assert.Equal(snapshot.FontUpdates, snapshot.Handler.FontUpdateCount);
						Assert.Equal(snapshot.Label.FontAutoScalingEnabled ? staleFont.PointSize : snapshot.FontSize,
							snapshot.Handler.PlatformView.Font.PointSize);
					}
				}

				await OpenFlyout(renderer);
				Assert.Same(contentRenderer, renderer.ViewController.ChildViewControllers
					.OfType<ShellFlyoutContentRenderer>().Single());

				foreach (var snapshot in snapshots)
				{
					if (categoryChanged || !snapshot.Label.FontAutoScalingEnabled)
						Assert.Equal(snapshot.FontSize, snapshot.Handler.PlatformView.Font.PointSize);
				}
			});
		}

		sealed class FlyoutFontTrackingLabel : Label
		{
			public int MeasureInvalidationCount { get; private set; }

			protected override void InvalidateMeasureOverride()
			{
				MeasureInvalidationCount++;
				base.InvalidateMeasureOverride();
			}
		}

		sealed class FlyoutFontTrackingLabelHandler : LabelHandler
		{
			static readonly IPropertyMapper<ILabel, ILabelHandler> FontTrackingMapper = CreateFontTrackingMapper();

			public int FontUpdateCount { get; private set; }

			public FlyoutFontTrackingLabelHandler() : base(FontTrackingMapper)
			{
			}

			static IPropertyMapper<ILabel, ILabelHandler> CreateFontTrackingMapper()
			{
				var mapper = new PropertyMapper<ILabel, ILabelHandler>(LabelHandler.Mapper);
				mapper.AppendToMapping(nameof(ITextStyle.Font), (handler, view) =>
					((FlyoutFontTrackingLabelHandler)handler).FontUpdateCount++);
				return mapper;
			}
		}

#endif

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, false, true)]
		[InlineData(false, true, false)]
		[InlineData(false, true, true)]
		[InlineData(true, false, false)]
		[InlineData(true, false, true)]
		[InlineData(true, true, false)]
		[InlineData(true, true, true)]
		public async Task FlyoutCellAndTemplateRootPreserveButtonTrait(bool hasIcon, bool hasDescription, bool hasHint)
		{
			const string description = "Flyout destination";
			const string hint = "Opens the destination";

			await RunShellTest(shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
				shell.ItemTemplate = new DataTemplate(() =>
				{
					var root = new Grid
					{
						ColumnDefinitions =
						{
							new ColumnDefinition { Width = GridLength.Auto },
							new ColumnDefinition { Width = GridLength.Star }
						}
					};
					var icon = new Image { WidthRequest = 24, HeightRequest = 24 };
					icon.SetBinding(Image.SourceProperty, nameof(FlyoutItem.FlyoutIcon));
					root.Add(icon);
					var title = new Label();
					title.SetBinding(Label.TextProperty, nameof(FlyoutItem.Title));
					root.Add(title, 1);

					if (hasDescription)
						SemanticProperties.SetDescription(root, description);
					if (hasHint)
						SemanticProperties.SetHint(root, hint);

					return root;
				});
				shell.Items.Add(new FlyoutItem
				{
					Title = "Destination",
					FlyoutIcon = hasIcon ? ImageSource.FromFile("white_tab.png") : null,
					Items = { new ShellContent { Content = new ContentPage() } }
				});
			}, async shell =>
			{
				var renderer = (ShellRenderer)shell.Handler;
				shell.FlyoutIsPresented = true;
				var flyout = renderer.ViewController.ChildViewControllers.OfType<ShellFlyoutContentRenderer>().Single();
				var table = flyout.View.FindDescendantView<UITableView>();
				Assert.NotNull(table);
				using var indexPath = NSIndexPath.FromRowSection(0, 0);
				await AssertEventually(() => table.CellAt(indexPath) is UIContainerCell);
				var cell = Assert.IsType<UIContainerCell>(table.CellAt(indexPath));
				var templateRoot = Assert.IsAssignableFrom<UIView>(cell.View.Handler.PlatformView);
				Assert.Contains(templateRoot, cell.ContentView.Subviews);

				Assert.True(cell.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Button),
					"The enclosing flyout cell must retain the Button trait (issue #34913).");
				Assert.True(templateRoot.AccessibilityTraits.HasFlag(UIAccessibilityTrait.Button),
					"The flyout template native root must retain the Button trait (issue #34913).");

				// Template semantics map to its native root, not to the enclosing cell.
				if (hasDescription)
					Assert.Equal(description, templateRoot.AccessibilityLabel);
				if (hasHint)
					Assert.Equal(hint, templateRoot.AccessibilityHint);
			});
		}

		[Theory(DisplayName = "Flyout Row Reloads After An Equal NSIndexPath Is Disposed")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task FlyoutRowReloadsAfterEqualIndexPathIsDisposed(bool offScreen)
		{
			await RunShellTest(shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
				shell.ItemTemplate = new DataTemplate(() =>
				{
					var title = new Label();
					title.SetBinding(Label.TextProperty, nameof(FlyoutItem.Title));
					return new Grid { HeightRequest = offScreen ? 60 : -1, Children = { title } };
				});

				for (int i = 0; i < (offScreen ? 40 : 2); i++)
					shell.Items.Add(new FlyoutItem { Title = $"Item {i}", Items = { new ShellContent { Content = new ContentPage() } } });
			}, async shell =>
			{
				var renderer = (ShellRenderer)shell.Handler;
				await OpenFlyout(renderer);
				var table = GetFlyoutPlatformView(renderer).FindDescendantView<UITableView>();
				Assert.NotNull(table);

				if (offScreen)
				{
					// Use actual row heights so we can check the result without making the row visible again.
					table.EstimatedRowHeight = 0;
					table.ReloadData();
				}

				var indexPath = NSIndexPath.FromRowSection(0, 0);
				await AssertEventually(() => table.CellAt(indexPath) is UIContainerCell);
				var cell = Assert.IsType<UIContainerCell>(table.CellAt(indexPath));
				var initialHeight = table.RectForRowAtIndexPath(indexPath).Height;

				if (offScreen)
				{
					var lastSection = table.NumberOfSections() - 1;
					var lastRow = table.NumberOfRowsInSection(lastSection) - 1;
					table.ScrollToRow(NSIndexPath.FromRowSection(lastRow, lastSection), UITableViewScrollPosition.Bottom, false);
					await AssertEventually(() => table.IndexPathForCell(cell) is null,
						message: "The cached flyout cell should no longer have a visible index path.");
					Assert.NotNull(cell.View);

					// A stale coordinate one past the end of the section must not be sent to UIKit.
					cell.SetIndexPath(NSIndexPath.FromRowSection(table.NumberOfRowsInSection(0), 0));
					cell.ReloadRow();
					cell.SetIndexPath(NSIndexPath.FromRowSection(0, 0));
				}

				// Small index paths are tagged pointers, so equal NSIndexPath instances share one managed
				// wrapper. Disposing an equal path elsewhere (as CollectionView.ScrollTo used to do) must
				// not prevent the flyout row from reloading when its content is remeasured (issue #41588).
				NSIndexPath.FromRowSection(0, 0).Dispose();

				var refreshedPath = NSIndexPath.FromRowSection(0, 0);
				var expectedHeight = initialHeight + 40;
				cell.View.HeightRequest = expectedHeight;

				await AssertEventually(
					() => (!offScreen || table.IndexPathForCell(cell) is null && table.CellAt(refreshedPath) is null)
						&& Math.Abs(table.RectForRowAtIndexPath(refreshedPath).Height - expectedHeight) < 1,
					timeout: 2000, message: $"The flyout row height should update to {expectedHeight} (initial {initialHeight}).");
			});
		}

		[Theory(DisplayName = "Opening The Flyout Moves Keyboard Focus To The First Default Item")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task OpeningFlyoutMovesKeyboardFocusToFirstDefaultItem(bool useShellHandler)
		{
			if (!(OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15)))
				return;

			// Issue #36972: an interactive footer control must not be the only thing keyboard focus can reach.
			var footerButton = new Button { Text = "Theme" };

			await RunFlyoutFocusTest(useShellHandler, shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
				shell.FlyoutFooter = footerButton;
				shell.ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, nameof(BaseShellItem.Title));
					label.BindingContextChanged += (_, _) =>
						label.IsVisible = (label.BindingContext as BaseShellItem)?.Title != "Hidden";
					return label;
				});
				AddFlyoutItems(shell, "Hidden", "Dashboard", "Projects");
			}, async (shell, flyout, requests) =>
			{
				// The default table is installed during the flyout content renderer's first layout pass,
				// which may not have completed yet when the handler is attached.
				UITableView table = null;
				await AssertEventually(() => (table = flyout.View.FindDescendantView<UITableView>()) is not null,
					timeout: 5000, message: "The flyout never installed its default items table.");
				Assert.True(table.AllowsFocus, "Flyout rows must be focusable for keyboard navigation (issue #36972).");
				Assert.False(table.SelectionFollowsFocus, "Moving keyboard focus must not select (navigate to) flyout items.");

				shell.FlyoutIsPresented = true;

				using var hiddenPath = NSIndexPath.FromRowSection(0, 0);
				using var dashboardPath = NSIndexPath.FromRowSection(1, 0);
				var source = Assert.IsAssignableFrom<ShellTableViewSource>(table.Source);
				await AssertEventually(() =>
					table.CellAt(dashboardPath) is UIContainerCell &&
					!source.CanFocusRow(table, hiddenPath));

				var dashboardCell = table.CellAt(dashboardPath);
				Assert.True(dashboardCell.CanBecomeFocused, "Visible flyout cells must be able to become focused.");
				using var preferred = source.GetIndexPathForPreferredFocusedView(table);
				Assert.Equal(1, (int)preferred.Row);

				var focusSystem = UIFocusSystem.Create(flyout.View);
				if (focusSystem is null)
				{
					// Focus interaction is unsupported on this device, so no handoff can be requested.
					Assert.Empty(requests);
					return;
				}

				await AssertEventually(() => requests.Count > 0);
				Assert.Same(table, Assert.Single(requests));

				// The landing item is only observable while the focus engine is active (hardware keyboard or
				// Mac Catalyst keyboard navigation); when it is, it must be the first visible row, not the footer.
				focusSystem.UpdateFocusIfNeeded();
				var focusedItem = focusSystem.FocusedItem as IUIFocusEnvironment;
				if (focusedItem is not null)
				{
					Assert.True(UIFocusSystem.Contains(dashboardCell, focusedItem) || ReferenceEquals(dashboardCell, focusedItem),
						$"Opening the flyout should focus the first visible item, but {focusedItem} is focused.");
				}

				requests.Clear();
				shell.FlyoutIsPresented = false;

				if (focusedItem is not null)
				{
					await AssertEventually(() => requests.Count > 0);
					Assert.False(UIFocusSystem.Contains(flyout.View, Assert.Single(requests)),
						"Closing the flyout with focus inside it should return focus to the detail.");
				}
				else
				{
					await Task.Delay(1000);
					Assert.Empty(requests);
				}
			});
		}

		[Theory(DisplayName = "Opening A Flyout With Custom Content Keeps UIKit Focus Resolution")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task OpeningFlyoutWithCustomContentDoesNotRedirectFocus(bool useShellHandler)
		{
			if (!(OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15)))
				return;

			await RunFlyoutFocusTest(useShellHandler, shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
				shell.FlyoutHeader = new Button { Text = "Header" };
				shell.FlyoutContent = new VerticalStackLayout { new Button { Text = "Custom item" } };
				AddFlyoutItems(shell, "Dashboard");
			}, async (shell, flyout, requests) =>
			{
				shell.FlyoutIsPresented = true;
				await Task.Delay(1000);
				Assert.Empty(requests);
			});
		}

		[Fact(DisplayName = "Switching A Locked Flyout To Flyout Moves Keyboard Focus To The Items")]
		public async Task SwitchingLockedFlyoutToFlyoutMovesKeyboardFocus()
		{
			if (!(OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15)))
				return;

			await RunFlyoutFocusTest(false, shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Locked;
				AddFlyoutItems(shell, "Dashboard", "Projects");
			}, async (shell, flyout, requests) =>
			{
				// The default table is installed during the flyout content renderer's first layout pass,
				// which a Locked flyout may not have completed yet when the handler is attached.
				UITableView table = null;
				await AssertEventually(() => (table = flyout.View.FindDescendantView<UITableView>()) is not null,
					timeout: 5000, message: "The locked flyout never installed its default items table.");
				await Task.Delay(500);
				Assert.Empty(requests);

				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
				Assert.True(shell.FlyoutIsPresented);

				if (UIFocusSystem.Create(flyout.View) is null)
					return;

				await AssertEventually(() => requests.Count > 0);
				Assert.Same(table, Assert.Single(requests));
			});
		}

		static void AddFlyoutItems(Shell shell, params string[] titles)
		{
			foreach (var title in titles)
			{
				shell.Items.Add(new FlyoutItem
				{
					Title = title,
					Items = { new ShellContent { Content = new ContentPage() } }
				});
			}
		}

		async Task RunFlyoutFocusTest(bool useShellHandler, Action<Shell> configure, Func<Shell, ShellFlyoutContentRenderer, List<IUIFocusEnvironment>, Task> test)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var shell = await CreateShellAsync(configure);
			var requests = new List<IUIFocusEnvironment>();
			ShellFlyoutFocus.FocusUpdateRequested = requests.Add;
			try
			{
				await CreateHandlerAndAddToWindow<IPlatformViewHandler>(shell, async handler =>
				{
					Assert.IsType(useShellHandler ? typeof(Controls.Handlers.ShellHandler) : typeof(ShellRenderer), handler);
					await OnNavigatedToAsync(shell.CurrentPage);
					var flyout = handler.ViewController.ChildViewControllers.OfType<ShellFlyoutContentRenderer>().Single();
					await test(shell, flyout, requests);
				});
			}
			finally
			{
				ShellFlyoutFocus.FocusUpdateRequested = null;
			}
		}

#if !MACCATALYST
		[Theory]
		[InlineData(null)]
		[InlineData(0)]
		[InlineData(100)]
		public async Task FlyoutHeaderRendererHasTheRightHeight(int? topMargin)
		{
			var flyoutHeaderHeight = 250;
			var layout = new Grid() { HeightRequest = flyoutHeaderHeight };
			layout.Children.Add(new Button() { HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill });

			if (topMargin is not null)
			{
				layout.Margin = new Thickness(0, topMargin.Value, 0, 0);
			}

			await RunShellTest(shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
				shell.FlyoutHeader = layout;
				shell.FlyoutContent = new ScrollView() { Content = new Label() { Text = "FlyoutContent" } };
			},
			// RunShellTest's callback signature was changed from Func<Shell, ShellHandler, Task>
			// to Func<Shell, Task> so Android handler subclasses can inherit the test without
			// a platform-specific handler type leaking into the shared callback signature.
			// The handler is now accessed directly from shell.Handler inside the lambda.
			async shell =>
			{
				var handler = (ShellRenderer)shell.Handler;
				await OpenFlyout(handler);
				var flyout = GetFlyoutPlatformView(handler);
				var header = flyout.Subviews.OfType<ShellFlyoutHeaderContainer>().First();

				// The flyout header's height should be equal to the requested height + the top margin.
				// The safe area should not be accounted for.
				Assert.Equal(flyoutHeaderHeight + (topMargin ?? 0), header.Frame.Height);
			});
		}
#endif

		[Fact]
		public async Task FlyoutHeaderLabelsAreArrangedWhenBoundTextChangesWithoutResizingHeader()
		{
			var displayName = new Label { FontSize = 16 };
			var orgName = new Label { FontSize = 16 };
			displayName.SetBinding(Label.TextProperty, "DisplayName");
			orgName.SetBinding(Label.TextProperty, "OrgName");

			var layout = new Grid
			{
				Margin = Thickness.Zero,
				SafeAreaEdges = SafeAreaEdges.None,
				HeightRequest = 120,
				Children =
				{
					new VerticalStackLayout
					{
						SafeAreaEdges = SafeAreaEdges.None,
						WidthRequest = 180,
						Spacing = 6,
						HorizontalOptions = LayoutOptions.Center,
						VerticalOptions = LayoutOptions.Center,
						Children = { displayName, orgName }
					}
				}
			};

			await RunShellTest(shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Locked;
				shell.FlyoutHeader = layout;
				shell.BindingContext = new { DisplayName = default(string), OrgName = default(string) };
			},
			async shell =>
			{
				await OnFrameSetToNotEmpty(layout);

				var header = Assert.IsType<ShellFlyoutHeaderContainer>(layout.ToPlatform().Superview);
				var displayNameView = Assert.IsAssignableFrom<UILabel>(displayName.Handler.PlatformView);
				var orgNameView = Assert.IsAssignableFrom<UILabel>(orgName.Handler.PlatformView);
				Assert.NotNull(header.Window);
				header.Superview.LayoutIfNeeded();
				header.LayoutIfNeeded();
				var originalHeaderFrame = header.Frame;

				shell.BindingContext = new
				{
					DisplayName = "Jane Doe",
					OrgName = "ArcGIS Enterprise: ArcGIS Enterprise"
				};

				// Do not request layout or resize the header: process only the pending invalidation.
				header.LayoutIfNeeded();

				Assert.Equal("Jane Doe", displayNameView.Text);
				Assert.Equal("ArcGIS Enterprise: ArcGIS Enterprise", orgNameView.Text);
				Assert.Equal(originalHeaderFrame, header.Frame);

				var displayNameFrame = displayNameView.ConvertRectToView(displayNameView.Bounds, header);
				var orgNameFrame = orgNameView.ConvertRectToView(orgNameView.Bounds, header);
				Assert.True(displayNameFrame.Width > 0 && displayNameFrame.Height > 0,
					"The updated display name must have a nonempty native frame.");
				Assert.True(orgNameFrame.Width > 0 && orgNameFrame.Height > displayNameFrame.Height,
					"The updated organization name must wrap over multiple lines.");

				var expectedOrgSize = orgNameView.SizeThatFits(
					new CGSize(orgNameFrame.Width, double.PositiveInfinity));
				AssertionExtensions.CloseEnough((double)expectedOrgSize.Height, orgNameFrame.Height,
					epsilon: 1, message: "The organization label must display all wrapped lines.");

				Assert.True(displayNameFrame.Y >= header.Bounds.Y &&
					orgNameFrame.Y + orgNameFrame.Height <= header.Bounds.Y + header.Bounds.Height,
					$"The updated labels must fit inside the unchanged header. Header bounds {header.Bounds}, layout {layout.ToPlatform().Frame}, stack {displayNameView.Superview?.Frame}, display name {displayNameFrame}, organization {orgNameFrame}, layout bounds {layout.Bounds}, stack bounds {((IView)layout.Children[0]).Frame}, " +
					$"layout desired {((IView)layout).DesiredSize}, stack desired {((IView)layout.Children[0]).DesiredSize}, " +
					$"layout safe area {layout.ToPlatform().SafeAreaInsets}, header safe area {header.SafeAreaInsets}, header margin {header.Margin}.");
				Assert.True(orgNameFrame.Y >= displayNameFrame.Y + displayNameFrame.Height,
					"The updated header labels must not overlap.");
			});
		}
	}
}