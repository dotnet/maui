using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests.Layouts
{
	public class GridLayoutTests
	{
		[Fact]
		public void RemovedMauiViewsHaveNoRowColumnInfo()
		{
			var gl = new Grid();
			var view = NSubstitute.Substitute.For<IView>();

			gl.Add(view);
			gl.SetRow(view, 2);

			// Check our assumptions
			Assert.Equal(2, gl.GetRow(view));

			// Okay, removing the View from the Grid should mean that any attempt to get row/column info
			// for that View should fail
			gl.Remove(view);

			Assert.Throws<KeyNotFoundException>(() => gl.GetRow(view));
			Assert.Throws<KeyNotFoundException>(() => gl.GetRowSpan(view));
			Assert.Throws<KeyNotFoundException>(() => gl.GetColumn(view));
			Assert.Throws<KeyNotFoundException>(() => gl.GetColumnSpan(view));
		}

		[Fact]
		public void AddedViewGetsDefaultRowAndColumn()
		{
			var gl = new Grid();
			var view = new Label();

			gl.Add(view);
			Assert.Equal(0, gl.GetRow(view));
			Assert.Equal(0, gl.GetColumn(view));
			Assert.Equal(1, gl.GetRowSpan(view));
			Assert.Equal(1, gl.GetColumnSpan(view));
		}

		[Fact]
		public void AddedMauiViewGetsDefaultRowAndColumn()
		{
			var gl = new Grid();
			var view = NSubstitute.Substitute.For<IView>();

			gl.Add(view);
			Assert.Equal(0, gl.GetRow(view));
			Assert.Equal(0, gl.GetColumn(view));
			Assert.Equal(1, gl.GetRowSpan(view));
			Assert.Equal(1, gl.GetColumnSpan(view));
		}

		[Fact]
		public void ChangingRowSpacingInvalidatesGrid()
		{
			var grid = new Grid();

			var handler = ListenForInvalidation(grid);
			grid.RowSpacing = 100;
			AssertInvalidated(handler);
		}

		[Fact]
		public void ChangingColumnSpacingInvalidatesGrid()
		{
			var grid = new Grid();

			var handler = ListenForInvalidation(grid);
			grid.ColumnSpacing = 100;
			AssertInvalidated(handler);
		}

		[Theory]
		[InlineData("Spacing")]
		[InlineData("Definition")]
		[InlineData("VirtualChildRow")]
		public void GridInvalidationNotifiesHandlerOnceAndPreservesEvents(string trigger)
		{
			var row = new RowDefinition(GridLength.Auto);
			var virtualChild = Substitute.For<IView>();
			var grid = new Grid { RowDefinitions = { row, new RowDefinition() } };
			grid.Add(virtualChild);
			var parent = new Grid { grid };

			var gridHandler = ListenForInvalidation(grid);
			var parentHandler = ListenForInvalidation(parent);
			int gridEvents = 0, parentEvents = 0;
			grid.MeasureInvalidated += (_, _) => gridEvents++;
			parent.MeasureInvalidated += (_, _) => parentEvents++;

			void Mutate()
			{
				switch (trigger)
				{
					case "Spacing":
						grid.RowSpacing = 10;
						break;
					case "Definition":
						row.Height = new GridLength(60);
						break;
					case "VirtualChildRow":
						grid.SetRow(virtualChild, 1);
						break;
				}
			}

			Mutate();

			gridHandler.Received(1).Invoke(nameof(IView.InvalidateMeasure), Arg.Any<object>());
			parentHandler.DidNotReceive().Invoke(nameof(IView.InvalidateMeasure), Arg.Any<object>());
			Assert.Equal(1, gridEvents);
			Assert.Equal(1, parentEvents);

			if (trigger != "VirtualChildRow")
			{
				Mutate();

				gridHandler.Received(1).Invoke(nameof(IView.InvalidateMeasure), Arg.Any<object>());
				Assert.Equal(1, gridEvents);
				Assert.Equal(1, parentEvents);
			}
		}

		[Theory]
		[InlineData("Array")]
		[InlineData("CopiedList")]
		[InlineData("OwnedList")]
		[InlineData("Converter")]
		public void ChangingConstructedColumnWidthInvalidatesGrid(string construction)
		{
			var grid = new Grid
			{
				ColumnDefinitions = CreateColumnDefinitions(construction)
			};

			var handler = ListenForInvalidation(grid);
			grid.ColumnDefinitions[0].Width = 0;
			AssertInvalidated(handler);
		}

		[Theory]
		[InlineData("Array")]
		[InlineData("CopiedList")]
		[InlineData("OwnedList")]
		[InlineData("Converter")]
		public void ChangingConstructedRowHeightInvalidatesGrid(string construction)
		{
			var definitions = new List<RowDefinition> { new RowDefinition(390) };
			var grid = new Grid
			{
				RowDefinitions = construction switch
				{
					"Array" => new RowDefinitionCollection(definitions.ToArray()),
					"CopiedList" => new RowDefinitionCollection(definitions, copy: true),
					"OwnedList" => new RowDefinitionCollection(definitions, copy: false),
					"Converter" => (RowDefinitionCollection)new RowDefinitionCollectionTypeConverter().ConvertFromInvariantString("390"),
					_ => throw new ArgumentOutOfRangeException(nameof(construction))
				}
			};

			var handler = ListenForInvalidation(grid);
			grid.RowDefinitions[0].Height = 0;
			AssertInvalidated(handler);
		}

		[Theory]
		[InlineData("Array", false)]
		[InlineData("CopiedList", false)]
		[InlineData("OwnedList", false)]
		[InlineData("Converter", false)]
		[InlineData("Array", true)]
		[InlineData("CopiedList", true)]
		[InlineData("OwnedList", true)]
		[InlineData("Converter", true)]
		public void RemovedConstructedColumnDoesNotInvalidateGrid(string construction, bool clear)
		{
			var grid = new Grid
			{
				ColumnDefinitions = CreateColumnDefinitions(construction)
			};
			var definition = grid.ColumnDefinitions[0];

			if (clear)
				grid.ColumnDefinitions.Clear();
			else
				grid.ColumnDefinitions.Remove(definition);

			var handler = ListenForInvalidation(grid);
			definition.Width = 0;
			handler.DidNotReceive().Invoke(Arg.Is(nameof(IView.InvalidateMeasure)), Arg.Any<object>());
		}

		static ColumnDefinitionCollection CreateColumnDefinitions(string construction)
		{
			var definitions = new List<ColumnDefinition> { new ColumnDefinition(390) };
			return construction switch
			{
				"Array" => new ColumnDefinitionCollection(definitions.ToArray()),
				"CopiedList" => new ColumnDefinitionCollection(definitions, copy: true),
				"OwnedList" => new ColumnDefinitionCollection(definitions, copy: false),
				"Converter" => (ColumnDefinitionCollection)new ColumnDefinitionCollectionTypeConverter().ConvertFromInvariantString("390"),
				_ => throw new ArgumentOutOfRangeException(nameof(construction))
			};
		}

		[Theory]
		[InlineData("Row", false)]
		[InlineData("RowSpan", false)]
		[InlineData("Column", false)]
		[InlineData("ColumnSpan", false)]
		[InlineData("Row", true)]
		[InlineData("RowSpan", true)]
		[InlineData("Column", true)]
		[InlineData("ColumnSpan", true)]
		public void ChangingChildGridPositionInvalidatesParent(string property, bool childIsGrid)
		{
			var parent = new Grid();
			View child = childIsGrid ? new Grid() : new Label();
			parent.Add(child);
			var handler = ListenForInvalidation(parent);

			switch (property)
			{
				case "Row":
					Grid.SetRow(child, 1);
					break;
				case "RowSpan":
					Grid.SetRowSpan(child, 2);
					break;
				case "Column":
					Grid.SetColumn(child, 1);
					break;
				case "ColumnSpan":
					Grid.SetColumnSpan(child, 2);
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(property));
			}

			AssertInvalidated(handler);
		}

		[Fact]
		public void ChangingChildRowInvalidatesGrid()
		{
			var grid = new Grid()
			{
				RowDefinitions = new RowDefinitionCollection
				{
					new RowDefinition(), new RowDefinition()
				}
			};

			var view = Substitute.For<IView>();
			grid.Add(view);

			var handler = ListenForInvalidation(grid);

			grid.SetRow(view, 1);

			AssertInvalidated(handler);
		}

		[Fact]
		public void ChangingChildColumnInvalidatesGrid()
		{
			var grid = new Grid()
			{
				ColumnDefinitions = new ColumnDefinitionCollection
				{
					new ColumnDefinition(), new ColumnDefinition()
				}
			};

			var view = Substitute.For<IView>();
			grid.Add(view);

			var handler = ListenForInvalidation(grid);

			grid.SetColumn(view, 1);

			AssertInvalidated(handler);
		}

		static IViewHandler ListenForInvalidation(IView view)
		{
			var handler = Substitute.For<IViewHandler>();
			view.Handler = handler;
			handler.ClearReceivedCalls();
			return handler;
		}

		static void AssertInvalidated(IViewHandler handler)
		{
			handler.Received().Invoke(Arg.Is(nameof(IView.InvalidateMeasure)), Arg.Any<object>());
		}

		[Fact]
		public void SharedRowDefinitionsInvalidateEveryGrid()
		{
			var row = new RowDefinition(GridLength.Auto);
			var shared = new RowDefinitionCollection { row };
			var first = new Grid { RowDefinitions = shared };
			var second = new Grid { RowDefinitions = shared };
			var firstHandler = ListenForInvalidation(first);
			var secondHandler = ListenForInvalidation(second);

			row.Height = new GridLength(42);

			AssertInvalidated(firstHandler);
			AssertInvalidated(secondHandler);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void ReplacedRowDefinitionsNoLongerInvalidateGrid(bool shared)
		{
			var old = new RowDefinitionCollection();
			// When shared, another grid owns the collection, so this one subscribes through ItemSizeChanged.
			var owner = shared ? new Grid { RowDefinitions = old } : null;
			var grid = new Grid { RowDefinitions = old };

			grid.RowDefinitions = new RowDefinitionCollection();
			var handler = ListenForInvalidation(grid);

			old.Add(new RowDefinition());

			handler.DidNotReceive().Invoke(Arg.Is(nameof(IView.InvalidateMeasure)), Arg.Any<object>());
			GC.KeepAlive(owner);
		}

		[Fact]
		public void RowDefinitionsNotifyExistingSubscribersBeforeANewGrid()
		{
			var definitions = new RowDefinitionCollection();
			var row = new RowDefinition();
			object seen = "unset";
			EventHandler handler = (_, _) => seen = row.BindingContext;
			definitions.ItemSizeChanged += handler;
			var grid = new Grid { BindingContext = "grid", RowDefinitions = definitions };

			definitions.Add(row);

			// The subscriber was there first, so it runs before the grid hands the row its binding context.
			Assert.Null(seen);
			Assert.Equal("grid", row.BindingContext);
			GC.KeepAlive(handler);
		}

		[Fact]
		public void SharedRowDefinitionsNotifyGridsInTheOrderTheyAttached()
		{
			var definitions = new RowDefinitionCollection();
			var first = new Grid { BindingContext = "first", RowDefinitions = definitions };
			var second = new Grid { BindingContext = "second", RowDefinitions = definitions };
			first.RowDefinitions = new RowDefinitionCollection();
			var third = new Grid { BindingContext = "third", RowDefinitions = definitions };
			var row = new RowDefinition();

			definitions.Add(row);

			// Each grid hands the shared row its own context, so the last grid notified wins.
			Assert.Equal("third", row.BindingContext);
			GC.KeepAlive(second);
			GC.KeepAlive(third);
		}

		[Fact]
		public void RowDefinitionsReassignedToAnotherGridInvalidateIt()
		{
			var first = new Grid();
			var definitions = first.RowDefinitions;
			first.RowDefinitions = new RowDefinitionCollection();
			var second = new Grid { RowDefinitions = definitions };
			var handler = ListenForInvalidation(second);

			definitions.Add(new RowDefinition());

			AssertInvalidated(handler);
		}

		[Fact]
		public async Task SharedRowDefinitionsDoNotLeakGrids()
		{
			// Long-lived collection, like one from App.Resources: the first grid becomes its owner and the
			// second subscribes through ItemSizeChanged; neither may be kept alive by the collection.
			var definitions = new RowDefinitionCollection { new RowDefinition() };
			var (first, second) = CreateGridsWithRowDefinitions(definitions);

			await TestHelpers.Collect();

			Assert.False(await first.WaitForCollect(), "First grid should not be alive!");
			Assert.False(await second.WaitForCollect(), "Second grid should not be alive!");

			// A collection whose owner was collected can be owned again.
			var grid = new Grid { RowDefinitions = definitions };
			var handler = ListenForInvalidation(grid);
			definitions.Add(new RowDefinition());
			AssertInvalidated(handler);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static (WeakReference, WeakReference) CreateGridsWithRowDefinitions(RowDefinitionCollection definitions)
			=> (new(new Grid { RowDefinitions = definitions }), new(new Grid { RowDefinitions = definitions }));

		[Fact]
		public void RowDefinitionsGetBindingContext()
		{
			var def = new RowDefinition();
			var def2 = new RowDefinition();

			var grid = new Grid()
			{
				RowDefinitions = new RowDefinitionCollection
				{
					def
				}
			};

			var context = new object();

			Assert.Null(def.BindingContext);
			Assert.Null(def2.BindingContext);

			grid.BindingContext = context;

			Assert.Equal(def.BindingContext, context);

			grid.RowDefinitions.Add(def2);

			Assert.Equal(def2.BindingContext, context);
		}

		[Fact]
		public void ColumnDefinitionsGetBindingContext()
		{
			var def = new ColumnDefinition();
			var def2 = new ColumnDefinition();

			var grid = new Grid()
			{
				ColumnDefinitions = new ColumnDefinitionCollection
				{
					def
				}
			};

			var context = new object();

			Assert.Null(def.BindingContext);
			Assert.Null(def2.BindingContext);

			grid.BindingContext = context;

			Assert.Equal(def.BindingContext, context);

			grid.ColumnDefinitions.Add(def2);

			Assert.Equal(def2.BindingContext, context);
		}

		[Fact, Category(TestCategory.Memory)]
		public async Task ColumnDefinitionDoesNotLeak()
		{
			// Long-lived column, like from a Style in App.Resources
			var columnDefinition = new ColumnDefinition();

			WeakReference CreateReference()
			{
				var grid = new Grid();
				grid.ColumnDefinitions.Add(columnDefinition);
				return new(grid);
			}

			WeakReference reference = CreateReference();

			await TestHelpers.Collect();

			Assert.False(await reference.WaitForCollect(), "Grid should not be alive!");

			// Ensure that the ColumnDefinition isn't collected during the test
			GC.KeepAlive(columnDefinition);
		}

		[Fact, Category(TestCategory.Memory)]
		public async Task SharedDefinitionsDoNotRetainCollectionsOfCollectedGrids()
		{
			// Long-lived definitions shared by many grids, like a static RowDefinition in C# markup.
			var row = new RowDefinition();
			var column = new ColumnDefinition();
			var collections = CreateGridsSharingDefinitions(row, column, 10);

			foreach (var collection in collections)
			{
				Assert.False(await collection.WaitForCollect(), "Definition collection of a collected Grid should not be alive!");
			}

			await TestHelpers.Collect();
			Assert.Equal(0, CountSizeChangedHandlers(row));
			Assert.Equal(0, CountSizeChangedHandlers(column));

			GC.KeepAlive(row);
			GC.KeepAlive(column);
		}

		[Fact, Category(TestCategory.Memory)]
		public async Task GridsSharingDefinitionsWithCollectedGridsAreStillInvalidated()
		{
			var row = new RowDefinition();
			var column = new ColumnDefinition();

			// The first grid subscribes before the definitions are shared, the last one after.
			var first = new Grid { RowDefinitions = { row, new RowDefinition() }, ColumnDefinitions = { column } };
			var collections = CreateGridsSharingDefinitions(row, column, 10);
			var last = new Grid { RowDefinitions = { row, row }, ColumnDefinitions = { column } };

			foreach (var collection in collections)
			{
				Assert.False(await collection.WaitForCollect(), "Definition collection of a collected Grid should not be alive!");
			}

			await TestHelpers.Collect();
			Assert.Equal(3, CountSizeChangedHandlers(row));
			Assert.Equal(2, CountSizeChangedHandlers(column));

			var firstHandler = ListenForInvalidation(first);
			var lastHandler = ListenForInvalidation(last);
			row.Height = new GridLength(42);
			AssertInvalidated(firstHandler);
			AssertInvalidated(lastHandler);

			firstHandler = ListenForInvalidation(first);
			lastHandler = ListenForInvalidation(last);
			column.Width = new GridLength(42);
			AssertInvalidated(firstHandler);
			AssertInvalidated(lastHandler);

			last.RowDefinitions.RemoveAt(0);
			first.RowDefinitions.Remove(row);
			Assert.Equal(1, CountSizeChangedHandlers(row));
			last.RowDefinitions[0] = new RowDefinition();
			Assert.Equal(0, CountSizeChangedHandlers(row));

			GC.KeepAlive(first);
			GC.KeepAlive(last);
		}

		static int CountSizeChangedHandlers(IDefinitionSizeChangedSource definition)
			=> definition.SizeChangedHandlers?.GetInvocationList().Length ?? 0;

		[MethodImpl(MethodImplOptions.NoInlining)]
		static List<WeakReference> CreateGridsSharingDefinitions(RowDefinition row, ColumnDefinition column, int count)
		{
			var collections = new List<WeakReference>();
			for (int i = 0; i < count; i++)
			{
				var grid = new Grid { RowDefinitions = { row }, ColumnDefinitions = { column } };
				collections.Add(new(grid.RowDefinitions));
				collections.Add(new(grid.ColumnDefinitions));
			}
			return collections;
		}

		[Fact]
		public async Task RowDefinitionDoesNotLeak()
		{
			// Long-lived row, like from a Style in App.Resources
			var row = new RowDefinition();
			var reference = CreateGridWithRow(row);

			await TestHelpers.Collect();

			Assert.False(await reference.WaitForCollect(), "Grid should not be alive!");
			GC.KeepAlive(row);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateGridWithRow(RowDefinition row)
		{
			var grid = new Grid();
			grid.RowDefinitions.Add(row);
			return new(grid);
		}
	}
}
