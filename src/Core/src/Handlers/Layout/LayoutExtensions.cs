using System;
using System.Buffers;

namespace Microsoft.Maui.Handlers
{
	internal static class LayoutExtensions
	{
		/// <summary>
		/// Returns the layout's children ordered by <see cref="IView.ZIndex"/>; ties keep their layout order.
		/// </summary>
		public static IView[] OrderByZIndex(this ILayout layout)
		{
			var count = layout.Count;
			var views = new IView[count];
			if (count == 0)
			{
				return views;
			}

			if (layout is IZIndexTrackingLayout { AllChildrenHaveDefaultZIndex: true })
			{
				for (int i = 0; i < count; i++)
				{
					views[i] = layout[i];
				}

				return views;
			}

			// The low 32 bits hold the child index, so keys are unique and the sort is stable.
			// The keys buffer is pooled so that ordering does not allocate per child.
			var keys = ArrayPool<long>.Shared.Rent(count);
			try
			{
				var sorted = true;
				for (int i = 0; i < count; i++)
				{
					var view = layout[i];
					views[i] = view;
					keys[i] = ((long)view.ZIndex << 32) | (uint)i;
					if (sorted && i > 0 && keys[i] < keys[i - 1])
					{
						sorted = false;
					}
				}

				if (!sorted)
				{
					Array.Sort(keys, views, 0, count);
				}
			}
			finally
			{
				ArrayPool<long>.Shared.Return(keys);
			}

			return views;
		}

		/// <summary>
		/// Returns the index at which <paramref name="view"/> belongs among the layout's platform children
		/// when they are ordered by <see cref="IView.ZIndex"/> (ties keep their layout order), or -1 when the
		/// view is not a child of the layout.
		/// </summary>
		/// <param name="layout">The layout containing the view.</param>
		/// <param name="view">The child view.</param>
		/// <param name="childIndexHint">The view's index in the layout, if known; otherwise -1.</param>
		public static int GetLayoutHandlerIndex(this ILayout layout, IView view, int childIndexHint = -1)
		{
			var count = layout.Count;
			switch (count)
			{
				case 0:
					return -1;
				case 1:
					return view == layout[0] ? 0 : -1;
			}

			// When no child has a z-index, the handler index is the child index, which avoids
			// reading the z-index of every child each time a child is added.
			if (layout is IZIndexTrackingLayout { AllChildrenHaveDefaultZIndex: true })
			{
				if ((uint)childIndexHint < (uint)count && layout[childIndexHint] == view)
				{
					return childIndexHint;
				}

				// Children are usually appended.
				if (layout[count - 1] == view)
				{
					return count - 1;
				}

				for (int i = 0; i < count - 1; i++)
				{
					if (layout[i] == view)
					{
						return i;
					}
				}

				return -1;
			}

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
