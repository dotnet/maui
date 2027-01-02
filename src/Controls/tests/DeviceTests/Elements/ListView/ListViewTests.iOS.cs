using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Compatibility)]
	public class ListViewTests : ControlsHandlerTestBase
	{
		void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
#pragma warning disable CS0618 // Type or member is obsolete
					handlers.AddHandler<ListView, ListViewRenderer>();
					handlers.AddHandler<ViewCell, ViewCellRenderer>();
#pragma warning restore CS0618 // Type or member is obsolete
					handlers.AddHandler<Label, LabelHandler>();
					handlers.AddHandler<Layout, LayoutHandler>();
				});
			});
		}

		[Theory]
		[InlineData(ListViewCachingStrategy.RetainElement)]
		[InlineData(ListViewCachingStrategy.RecycleElement)]
		public async Task RealizingCellsDoesNotCreateChildrenStoresForLeafViews(ListViewCachingStrategy cachingStrategy)
		{
			SetupBuilder();

			var leaves = new List<Label>();
#pragma warning disable CS0618 // Type or member is obsolete
			var listView = new ListView(cachingStrategy)
			{
				ItemsSource = Enumerable.Range(0, 5).ToArray(),
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					leaves.Add(label);
					return new ViewCell { View = new VerticalStackLayout { label } };
				}),
			};
#pragma warning restore CS0618 // Type or member is obsolete

			await CreateHandlerAndAddToWindow<ListViewRenderer>(listView, handler =>
			{
				var tableView = handler.Control;
				tableView.ReloadData();
				tableView.LayoutIfNeeded();

				Assert.NotEmpty(tableView.VisibleCells);
				Assert.NotEmpty(leaves);

				// Reading an element's logical children through IElementController creates its children
				// store, so a walk over every element of every realized cell would show up here.
				foreach (var leaf in leaves)
					Assert.Same(Element.EmptyChildren, leaf.LogicalChildrenInternal);
			});
		}

#if !MACCATALYST
		// ListView ignores the requested caching strategy on Mac Catalyst (see the ListView constructor), so
		// cells are never recycled there and these recycling assertions cannot apply.
		[Fact]
		public async Task RecycledCellsKeepTheirReuseIdentifiersAndAreReused()
		{
			SetupBuilder();

			var evenTemplate = new DataTemplate(() => CreateCell());
			var oddTemplate = new DataTemplate(() => CreateCell());
#pragma warning disable CS0618 // Type or member is obsolete
			var listView = new ListView(ListViewCachingStrategy.RecycleElement)
			{
				ItemsSource = Enumerable.Range(0, 6).ToArray(),
				ItemTemplate = new FuncTemplateSelector(item => (int)item % 2 == 0 ? evenTemplate : oddTemplate),
			};
#pragma warning restore CS0618 // Type or member is obsolete

			await CreateHandlerAndAddToWindow<ListViewRenderer>(listView, handler =>
			{
				var tableView = handler.Control;
				tableView.ReloadData();
				tableView.LayoutIfNeeded();

				var cells = tableView.VisibleCells;
				Assert.Equal(6, cells.Length);
				var reuseIdentifiers = cells.Select(c => c.ReuseIdentifier.ToString()).ToArray();

				// Each template keeps the ContextActionsCell.Key + template id identifier
				var even = reuseIdentifiers[0];
				var odd = reuseIdentifiers[1];
				Assert.StartsWith(ContextActionsCell.Key, even, System.StringComparison.Ordinal);
				Assert.StartsWith(ContextActionsCell.Key, odd, System.StringComparison.Ordinal);
				Assert.NotEqual(even, odd);
				for (int i = 0; i < reuseIdentifiers.Length; i++)
					Assert.Equal(i % 2 == 0 ? even : odd, reuseIdentifiers[i]);

				tableView.ReloadData();
				tableView.LayoutIfNeeded();

				// Reloading dequeues the existing cells rather than creating new ones
				var reloaded = tableView.VisibleCells;
				Assert.Equal(cells.Length, reloaded.Length);
				Assert.All(reloaded, c => Assert.Contains(c, cells));
				Assert.Equal(reuseIdentifiers, reloaded.Select(c => c.ReuseIdentifier.ToString()).ToArray());
			});

#pragma warning disable CS0618 // Type or member is obsolete
			static ViewCell CreateCell()
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, ".");
				return new ViewCell { View = label };
			}
#pragma warning restore CS0618 // Type or member is obsolete
		}

		[Fact]
		public async Task ContextActionsAddedToARecycledCellAfterItIsShownCreateAndUpdateButtons()
		{
			SetupBuilder();

#pragma warning disable CS0618 // Type or member is obsolete
			var listView = new ListView(ListViewCachingStrategy.RecycleElement)
			{
				ItemsSource = Enumerable.Range(0, 3).ToArray(),
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return new ViewCell { View = label };
				}),
			};
#pragma warning restore CS0618 // Type or member is obsolete

			await CreateHandlerAndAddToWindow<ListViewRenderer>(listView, handler =>
			{
				var tableView = handler.Control;
				tableView.ReloadData();
				tableView.LayoutIfNeeded();

				var platformCell = Assert.IsType<ContextActionsCell>(tableView.CellAt(Foundation.NSIndexPath.FromRowSection(0, 0)));
#pragma warning disable CS0618 // Type or member is obsolete
				var cell = Assert.IsAssignableFrom<ViewCell>(((Microsoft.Maui.Controls.Compatibility.INativeElementView)platformCell).Element);
#pragma warning restore CS0618 // Type or member is obsolete
				Assert.Empty(ButtonTitles(platformCell));

				// The recycled cell was shown without context actions, so adding one later has to create its button.
				var menuItem = new MenuItem { Text = "Delete" };
				cell.ContextActions.Add(menuItem);
				Assert.Equal(new[] { "Delete" }, ButtonTitles(platformCell));

				// Menu item changes update the buttons through the cell's menu item subscription.
				menuItem.Text = "Remove";
				Assert.Equal(new[] { "Remove" }, ButtonTitles(platformCell));

				cell.ContextActions.Remove(menuItem);
				Assert.Empty(ButtonTitles(platformCell));

				// A removed menu item is no longer observed.
				menuItem.Text = "Archive";
				Assert.Empty(ButtonTitles(platformCell));
			});

			static string[] ButtonTitles(UIKit.UIView view)
			{
				var titles = new List<string>();
				Collect(view, titles);
				return titles.ToArray();

				static void Collect(UIKit.UIView view, List<string> titles)
				{
					foreach (var subview in view.Subviews)
					{
						if (subview is UIButton button)
						{
							button.LayoutIfNeeded();
							var label = button.TitleLabel;
							var title = Assert.IsType<string>(button.CurrentTitle);
							Assert.Equal(title, label.Text);
							using var caption = new Foundation.NSString(title);
							var titleWidth = caption.GetSizeUsingAttributes(new UIStringAttributes { Font = label.Font }).Width;
							Assert.True(label.Bounds.Width >= titleWidth - 1, "The laid-out label must fit the title.");
							Assert.True(button.Bounds.Width >= titleWidth + 30 - 1, "The action must fit the title and both side insets.");
							titles.Add(title);
						}
						else if (subview is not ViewCellRenderer.ViewTableCell)
							Collect(subview, titles);
					}
				}
			}
		}

		class FuncTemplateSelector : DataTemplateSelector
		{
			readonly System.Func<object, DataTemplate> _select;

			public FuncTemplateSelector(System.Func<object, DataTemplate> select) => _select = select;

			protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => _select(item);
		}
#endif
	}
}
