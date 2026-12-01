using System;

namespace Microsoft.Maui.Handlers
{
	internal static class LayoutExtensions
	{
		// Stable insertion sort instead of LINQ OrderBy, which keeps the ordered-iterator machinery alive.
		public static IView[] OrderByZIndex(this ILayout layout)
		{
			var count = layout.Count;
			var views = new IView[count];
			for (int i = 0; i < count; i++)
			{
				var view = layout[i];
				var zIndex = view.ZIndex;
				var j = i - 1;
				while (j >= 0 && views[j].ZIndex > zIndex)
				{
					views[j + 1] = views[j];
					j--;
				}
				views[j + 1] = view;
			}

			return views;
		}

		public static int GetLayoutHandlerIndex(this ILayout layout, IView view)
		{
			var count = layout.Count;
			switch (count)
			{
				case 0:
					return -1;
				case 1:
					return view == layout[0] ? 0 : -1;
				default:
					var found = false;
					var zIndex = view.ZIndex;
					var lowerViews = 0;

					for (int i = 0; i < count; i++)
					{
						var child = layout[i];
						var childZIndex = child.ZIndex;

						if (child == view)
						{
							found = true;
						}

						if (childZIndex < zIndex || !found && childZIndex == zIndex)
						{
							++lowerViews;
						}
					}

					return found ? lowerViews : -1;
			}
		}
	}
}
