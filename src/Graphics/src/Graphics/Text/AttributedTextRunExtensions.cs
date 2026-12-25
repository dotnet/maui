using System;
using System.Collections.Generic;
using Microsoft.Maui.Graphics.Text;

namespace Microsoft.Maui.Graphics.Text
{
	public static class AttributedTextRunExtensions
	{
		public static int GetEnd(this IAttributedTextRun run)
		{
			if (run == null)
				return 0;

			return run.Start + run.Length;
		}

		public static bool Intersects(
			this IAttributedTextRun first,
			IAttributedTextRun second)
		{
			if (first == null || second == null)
				return false;

			if (first.Start < second.GetEnd())
				return first.GetEnd() > second.Start;

			return false;
		}

		public static bool Intersects(
			this IAttributedTextRun first,
			int start,
			int length)
		{
			if (first == null)
				return false;

			var end = start + length;
			if (first.Start < end)
				return first.GetEnd() > start;

			return false;
		}

		public static bool IntersectsExactly(
			this IAttributedTextRun first,
			IAttributedTextRun second)
		{
			if (first == null || second == null)
				return false;

			return first.Start == second.Start && first.Length == second.Length;
		}

		public static bool IntersectsExactly(
			this IAttributedTextRun first,
			int start,
			int length)
		{
			if (first == null)
				return false;

			return first.Start == start && first.Length == length;
		}

		public static IList<IAttributedTextRun> CalculatedIntersections(
			this IAttributedTextRun first,
			IAttributedTextRun second)
		{
			var intersections = new List<IAttributedTextRun>();
			var firstEnd = first.GetEnd();
			var secondEnd = second.GetEnd();
			var overlapStart = Math.Max(first.Start, second.Start);
			var overlapEnd = Math.Min(firstEnd, secondEnd);
			var earlier = first.Start <= second.Start ? first : second;
			var later = firstEnd >= secondEnd ? first : second;

			if (overlapStart >= overlapEnd)
			{
				intersections.Add(earlier);
				intersections.Add(earlier == first ? second : first);
				return intersections;
			}

			if (earlier.Start < overlapStart)
				intersections.Add(new AttributedTextRun(earlier.Start, overlapStart - earlier.Start, earlier.Attributes));

			intersections.Add(new AttributedTextRun(overlapStart, overlapEnd - overlapStart, first.Attributes.Union(second.Attributes)));

			if (later.GetEnd() > overlapEnd)
				intersections.Add(new AttributedTextRun(overlapEnd, later.GetEnd() - overlapEnd, later.Attributes));

			return intersections;
		}

		public static void Optimize(this List<IAttributedTextRun> runs, int textLength)
		{
			runs.RemoveAll(static run => run.Length == 0);

			// Loop through the runs and make sure that they don't extend beyond the bounds of the text.
			for (int i = 0; i < runs.Count; i++)
			{
				var run = runs[i];
				var end = run.GetEnd();

				if (run.Start < 0 || end > textLength)
				{
					var start = Math.Max(run.Start, 0);
					var maxLength = textLength - start;
					var length = Math.Min(run.Length, maxLength);
					if (length > 0)
						runs[i] = new AttributedTextRun(start, length, run.Attributes);
					else
						runs.RemoveAt(i--);
				}
			}

			runs.Sort(AttributedTextRunComparer.Instance);

			// Loop through the runs and join the ones that overlap.
			IAttributedTextRun previous = null;
			for (int i = 0; i < runs.Count; i++)
			{
				var run = runs[i];

				if (previous != null)
				{
					if (previous.IntersectsExactly(run))
					{
						var combined = previous.Attributes.Union(run.Attributes);
						run = runs[i - 1] = new AttributedTextRun(run.Start, run.Length, combined);
						runs.RemoveAt(i--);
					}
					else if (previous.Intersects(run))
					{
						var intersections = previous.CalculatedIntersections(run);
						runs.RemoveAt(i--);
						runs.RemoveAt(i);
						runs.InsertRange(i++, intersections);
						run = runs[i];
						runs.Sort(AttributedTextRunComparer.Instance);
					}
				}

				previous = run;
			}
		}
	}
}
