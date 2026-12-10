#nullable enable
using System;
using System.Linq;
using Microsoft.Maui.Handlers;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests.Layouts
{
	[Category("Layout")]
	public class LayoutZIndexTrackingTests : BaseTestFixture
	{
		static bool AllDefault(Layout layout) => ((IZIndexTrackingLayout)layout).AllChildrenHaveDefaultZIndex;

		[Fact]
		public void TracksChildrenZIndexAcrossMutations()
		{
			var layout = new VerticalStackLayout();
			var plain = new BoxView();
			var raised = new BoxView { ZIndex = 5 };
			Assert.True(AllDefault(layout));

			layout.Add(plain);
			Assert.True(AllDefault(layout));

			layout.Add(raised);
			Assert.False(AllDefault(layout));

			layout.Remove(raised);
			Assert.True(AllDefault(layout));

			layout.Insert(0, raised);
			Assert.False(AllDefault(layout));

			layout[0] = new BoxView();
			Assert.True(AllDefault(layout));

			layout[0] = raised;
			Assert.False(AllDefault(layout));

			layout.Clear();
			Assert.True(AllDefault(layout));
		}

		[Fact]
		public void TracksZIndexChangesAfterAdd()
		{
			var layout = new VerticalStackLayout();
			var child = new BoxView();
			layout.Add(child);
			layout.Add(new BoxView());

			child.ZIndex = 3;
			Assert.False(AllDefault(layout));

			child.ZIndex = -2;
			Assert.False(AllDefault(layout));

			child.ZIndex = 0;
			Assert.True(AllDefault(layout));

			child.ZIndex = 1;
			layout.Remove(child);
			Assert.True(AllDefault(layout));

			// Changes on a removed child no longer affect the layout.
			child.ZIndex = 0;
			child.ZIndex = 7;
			Assert.True(AllDefault(layout));
		}

		[Fact]
		public void OrdersSurvivingDuplicateAfterRemovingOneOccurrence()
		{
			var raised = new BoxView();
			var other = new BoxView();
			var layout = new Grid { raised, raised };

			layout.RemoveAt(0);
			raised.ZIndex = 1;
			layout.Add(other);

			Assert.Equal(new IView[] { other, raised }, layout.OrderByZIndex());
			layout.Clear();
			Assert.True(AllDefault(layout));
		}

		[Fact]
		public void DefaultZIndexChildrenDoNotAllocateMembership()
		{
			var layout = new Grid { new BoxView(), new BoxView(), new BoxView() };
			var membership = typeof(Layout).GetField("_zIndexMembership",
				System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

			Assert.Null(membership.GetValue(layout));
			((BoxView)layout[1]).ZIndex = 1;
			Assert.NotNull(membership.GetValue(layout));
		}

		[Theory]
		[InlineData("Add")]
		[InlineData("Insert")]
		[InlineData("Replace")]
		public void TracksZIndexChangedDuringParenting(string operation)
		{
			var layout = new Grid();
			var child = new BoxView();
			var sibling = new BoxView();
			child.ParentChanging += (_, args) =>
			{
				if (args.NewParent == layout)
					child.ZIndex = 1;
			};

			switch (operation)
			{
				case "Add":
					layout.Add(child);
					layout.Add(sibling);
					break;
				case "Insert":
					layout.Add(sibling);
					layout.Insert(0, child);
					break;
				default:
					layout.Add(new BoxView());
					layout.Add(sibling);
					layout[0] = child;
					break;
			}

			Assert.Equal(new IView[] { sibling, child }, layout.OrderByZIndex());
			child.ZIndex = 0;
			Assert.True(AllDefault(layout));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TracksZIndexChangesDuringNestedParenting(bool changeBeforeNestedAssignment)
		{
			var layout = new Grid();
			var child = new BoxView { ZIndex = 1 };
			bool assigned = false;
			child.ParentChanging += (_, args) =>
			{
				if (!assigned && args.NewParent == layout)
				{
					assigned = true;
					if (changeBeforeNestedAssignment)
						child.ZIndex = 0;
					child.Parent = layout;
					if (!changeBeforeNestedAssignment)
						child.ZIndex = 0;
				}
			};

			layout.Add(child);
			Assert.True(AllDefault(layout));

			var sibling = new BoxView { ZIndex = -1 };
			layout.Add(sibling);
			Assert.Equal(new IView[] { sibling, child }, layout.OrderByZIndex());
		}

		[Fact]
		public void DoesNotDoubleCountChangesReportedThroughParentOverride()
		{
			var layout = new Grid { new BoxView() };
			var child = new BoxView { ParentOverride = layout };
			child.PropertyChanging += (_, args) =>
			{
				if (args.PropertyName == nameof(Element.Parent))
					child.ZIndex = 1;
			};

			layout.Add(child);
			Assert.False(AllDefault(layout));

			child.ZIndex = 0;
			Assert.True(AllDefault(layout));
		}

		[Fact]
		public void ZIndexUpdatesDoNotSearchForEachChild()
		{
			const int count = 100;
			var layout = new VerticalStackLayout();
			var comparisons = new int[1];
			var children = new EqualityCountingBox[count];
			for (int i = 0; i < count; i++)
			{
				children[i] = new EqualityCountingBox(comparisons);
				layout.Add(children[i]);
			}

			comparisons[0] = 0;
			foreach (var child in children)
				child.ZIndex = 1;
			Assert.False(AllDefault(layout));
			foreach (var child in children)
				child.ZIndex = 0;
			Assert.True(AllDefault(layout));
			Assert.True(comparisons[0] <= 2 * count, $"Equals was called {comparisons[0]} times");
		}

		sealed class EqualityCountingBox(int[] comparisons) : BoxView
		{
			public override bool Equals(object? obj)
			{
				comparisons[0]++;
				return ReferenceEquals(this, obj);
			}

			public override int GetHashCode() => base.GetHashCode();
		}

		[Fact]
		public void ChangesOnLogicalOnlyChildDoNotAffectLayoutZOrder()
		{
			var layout = new VerticalStackLayout();
			layout.Add(new BoxView { ZIndex = 1 });
			var logicalOnly = new BoxView { ZIndex = 1 };
			layout.AddLogicalChild(logicalOnly);

			logicalOnly.ZIndex = 0;

			Assert.Same(layout, logicalOnly.Parent);
			Assert.False(AllDefault(layout));
		}

		[Fact]
		public void NonVisualElementChildrenDisableFastPath()
		{
			var layout = new VerticalStackLayout();
			var view = Substitute.For<IView>();

			layout.Add(view);
			Assert.False(AllDefault(layout));

			layout.Remove(view);
			Assert.True(AllDefault(layout));
		}

		[Fact]
		public void HandlerIndexMatchesZOrderAcrossRandomMutations()
		{
			var random = new Random(1234);
			var layout = new Grid();

			for (int step = 0; step < 500; step++)
			{
				switch (random.Next(6))
				{
					case 0:
					case 1:
						layout.Add(new BoxView { ZIndex = random.Next(4) == 0 ? random.Next(-2, 3) : 0 });
						break;
					case 2 when layout.Count > 0:
						layout.Insert(random.Next(layout.Count), new BoxView());
						break;
					case 3 when layout.Count > 0:
						layout.RemoveAt(random.Next(layout.Count));
						break;
					case 4 when layout.Count > 0:
						((BoxView)layout[random.Next(layout.Count)]).ZIndex = random.Next(3) == 0 ? random.Next(-2, 3) : 0;
						break;
					case 5 when layout.Count > 0:
						layout[random.Next(layout.Count)] = new BoxView { ZIndex = random.Next(4) == 0 ? 1 : 0 };
						break;
				}

				Assert.Equal(layout.All(c => c.ZIndex == 0), AllDefault(layout));

				var expected = layout
					.Select((view, index) => (view, index))
					.OrderBy(x => x.view.ZIndex)
					.ThenBy(x => x.index)
					.Select(x => x.view)
					.ToArray();

				Assert.Equal(expected, layout.OrderByZIndex());
				for (int i = 0; i < expected.Length; i++)
				{
					Assert.Equal(i, layout.GetLayoutHandlerIndex(expected[i]));
					Assert.Equal(i, layout.GetLayoutHandlerIndex(expected[i], layout.IndexOf(expected[i])));
				}
			}
		}
	}
}
