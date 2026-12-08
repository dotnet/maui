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
