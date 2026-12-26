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

			var previous = -1;
			for (int i = 0; i < runs.Count; i++)
			{
				var run = runs[i];
				if (run.GetEnd() <= run.Start)
					continue;

				if (previous >= 0 && runs[previous].GetEnd() > run.Start)
				{
					MergeOverlappingRuns(runs, previous);
					break;
				}
				previous = i;
			}
		}

		static void MergeOverlappingRuns(List<IAttributedTextRun> runs, int first)
		{
			var merged = new List<IAttributedTextRun>(runs.Count - first);
			var active = new List<IAttributedTextRun>();
			var index = first;
			var start = runs[index].Start;

			// Sweep the original run boundaries without letting split fragments change precedence.
			while (index < runs.Count || active.Count > 0)
			{
				for (int i = active.Count - 1; i >= 0; i--)
				{
					if (active[i].GetEnd() == start)
						active.RemoveAt(i);
				}

				while (index < runs.Count && runs[index].Start == start)
				{
					var run = runs[index++];
					if (run.GetEnd() > start)
						active.Add(run);
					else
						merged.Add(run);
				}

				var end = index < runs.Count ? runs[index].Start : int.MaxValue;
				if (active.Count == 1)
				{
					var run = active[0];
					var runEnd = run.GetEnd();
					end = Math.Min(end, runEnd);
					merged.Add(run.Start == start && runEnd == end
						? run
						: new AttributedTextRun(start, end - start, run.Attributes));
				}
				else if (active.Count > 1)
				{
					var combined = new TextAttributes();
					foreach (var run in active)
					{
						end = Math.Min(end, run.GetEnd());
						foreach (var entry in run.Attributes)
							combined[entry.Key] = entry.Value;
					}
					merged.Add(new AttributedTextRun(start, end - start, combined));
				}

				start = end;
			}

			runs.RemoveRange(first, runs.Count - first);
			runs.AddRange(merged);
		}
	}
}
