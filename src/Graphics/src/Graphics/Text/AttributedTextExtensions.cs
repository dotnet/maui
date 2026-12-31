using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Maui.Graphics.Text;

namespace Microsoft.Maui.Graphics.Text
{
	public static class AttributedTextExtensions
	{
		public static IAttributedText Optimize(this IAttributedText attributedText)
		{
			if (attributedText?.Text == null)
				return null;

			if (attributedText is AbstractAttributedText abstractAttributedText && abstractAttributedText.Optimal)
				return attributedText;

			var start = 0;
			var attributeIndex = 0;
			var text = attributedText.Text;
			var length = text.Length;
			var runs = new List<IAttributedTextRun>();
			attributedText.CreateParagraphRun(start, length, runs, attributeIndex);
			return new AttributedText(text, runs, true);
		}

		internal static List<IAttributedTextRun> OptimizeRuns(this IAttributedText attributedText)
		{
			if (attributedText?.Text == null)
				return null;

			if (attributedText is AbstractAttributedText abstractAttributedText && abstractAttributedText.Optimal)
			{
				if (attributedText.Runs == null)
					return null;

				if (attributedText.Runs is List<IAttributedTextRun> list)
					return list;

				return attributedText.Runs.ToList();
			}

			var start = 0;
			var attributeIndex = 0;
			var text = attributedText.Text;
			var length = text.Length;
			var runs = new List<IAttributedTextRun>();
			attributedText.CreateParagraphRun(start, length, runs, attributeIndex);
			return runs;
		}

		public static IReadOnlyList<IAttributedText> CreateParagraphs(this IAttributedText attributedText)
		{
			if (attributedText?.Text == null)
				return null;

			List<IAttributedText> paragraphs = new List<IAttributedText>();

			int start = 0;
			int attributeIndex = 0;

			using (var sr = new StringReader(attributedText.Text))
			{
				string line;
				while ((line = sr.ReadLine()) != null)
				{
					var length = line.Length;

					var runs = new List<IAttributedTextRun>();
					attributeIndex = attributedText.CreateParagraphRun(start, length, runs, attributeIndex);

					var paragraph = new AttributedText(line, runs);
					paragraphs.Add(paragraph);

					start += length;
					if (start < attributedText.Text.Length && attributedText.Text[start] == '\r')
						start++;
					if (start < attributedText.Text.Length && attributedText.Text[start] == '\n')
						start++;
				}
			}

			return paragraphs;
		}

		public static int CreateParagraphRun(
			this IAttributedText text,
			int start,
			int length,
			IList<IAttributedTextRun> runs,
			int startIndexForSearch = 0)
		{
			// If the text doesn't have any runs, then we can simply return
			if (text.Runs == null || text.Runs.Count == 0)
				return 0;

			// If we've already reached the end of the runs, we can simply return
			if (!(startIndexForSearch < text.Runs.Count))
				return startIndexForSearch;

			var end = start + length;
			var index = startIndexForSearch;
			var firstPendingIndex = text.Runs.Count;

			do
			{
				var run = text.Runs[index];

				// A run at or beyond the exclusive end belongs to a later paragraph.
				if (end <= run.Start)
					break;

				if (run.Intersects(start, length))
				{
					var runEnd = run.GetEnd();
					var overlapStart = Math.Max(run.Start, start);
					var overlapLength = Math.Min(runEnd, end) - overlapStart;
					if (overlapLength > 0)
						runs.Add(new AttributedTextRun(overlapStart - start, overlapLength, run.Attributes));

					// Retain the first spanning run without skipping later overlaps.
					if (runEnd > end && index < firstPendingIndex)
						firstPendingIndex = index;
				}

				index++;
			} while (index < text.Runs.Count);

			return Math.Min(index, firstPendingIndex);
		}

		public static IList<AttributedTextBlock> CreateBlocks(this IAttributedText text)
		{
			if (text?.Text == null)
				return null;

			var runs = text.Runs;
			if (runs?.Count > 0 && NeedsAttributeRangeComposition(runs))
				return CreateOverlappingBlocks(text.Text, runs);

			var blocks = new List<AttributedTextBlock>();

			var start = 0;
			var end = text.Text.Length;

			if (runs?.Count > 0)
			{
				for (var i = 0; i < runs.Count; i++)
				{
					var run = runs[i];
					if (start < run.Start)
					{
						var noAttrLength = run.Start - start;
						var noAttrValue = text.Text.Substring(start, noAttrLength);
						blocks.Add(new AttributedTextBlock(noAttrValue, null));
						start = run.Start;
					}

					var length = run.Length;
					if (length > 0)
					{
						var value = text.Text.Substring(start, length);
						blocks.Add(new AttributedTextBlock(value, run.Attributes));
						start = run.GetEnd();
					}
#if DEBUG
					else
						System.Diagnostics.Debug.WriteLine("Length should not be less then 0");
#endif
				}
			}

			if (start < end)
			{
				var value = text.Text.Substring(start);
				blocks.Add(new AttributedTextBlock(value, null));
			}

			return blocks;
		}

		internal static bool NeedsAttributeRangeComposition(IReadOnlyList<IAttributedTextRun> runs)
		{
			var previousEnd = 0;
			for (var i = 0; i < runs.Count; i++)
			{
				var run = runs[i];
				if (run.Length <= 0)
					continue;

				if (run.Start < previousEnd)
					return true;

				previousEnd = run.GetEnd();
			}

			return false;
		}

		internal static int GetAttributeRangeEnd(IReadOnlyList<IAttributedTextRun> runs, int start, int end, out ITextAttributes attributes)
		{
			// The range ends at the next boundary where the set of active styles can change.
			attributes = null;
			TextAttributes combined = null;
			for (var i = 0; i < runs.Count; i++)
			{
				var run = runs[i];
				var runEnd = run.GetEnd();
				if (run.Length <= 0 || runEnd <= start)
					continue;

				if (run.Start > start)
				{
					end = Math.Min(end, run.Start);
					continue;
				}

				end = Math.Min(end, runEnd);
				if (run.Attributes == null)
					continue;

				if (attributes == null)
					attributes = run.Attributes;
				else if (combined == null)
					attributes = combined = new TextAttributes(attributes, run.Attributes);
				else
				{
					foreach (var entry in run.Attributes)
						combined[entry.Key] = entry.Value;
				}
			}

			return end;
		}

		private static IList<AttributedTextBlock> CreateOverlappingBlocks(string text, IReadOnlyList<IAttributedTextRun> runs)
		{
			var boundaries = new List<(int Position, int RunIndex, bool IsStart)>();
			for (var i = 0; i < runs.Count; i++)
			{
				var run = runs[i];
				var runStart = Math.Max(0, run.Start);
				var runEnd = Math.Min(text.Length, run.GetEnd());
				if (runEnd <= runStart)
					continue;

				boundaries.Add((runStart, i, true));
				boundaries.Add((runEnd, i, false));
			}
			boundaries.Sort(static (first, second) => first.Position.CompareTo(second.Position));

			var blocks = new List<AttributedTextBlock>();
			// Preserve run order so later values win for the same attribute.
			var active = new SortedSet<int>();
			var start = 0;
			foreach (var boundary in boundaries)
			{
				if (boundary.Position > start)
				{
					ITextAttributes attributes = null;
					TextAttributes combined = null;
					foreach (var index in active)
					{
						var next = runs[index].Attributes;
						if (next == null)
							continue;

						if (attributes == null)
							attributes = next;
						else if (combined == null)
							combined = new TextAttributes(attributes, next);
						else
						{
							foreach (var entry in next)
								combined[entry.Key] = entry.Value;
						}
					}

					blocks.Add(new AttributedTextBlock(text.Substring(start, boundary.Position - start), combined ?? attributes));
					start = boundary.Position;
				}

				if (boundary.IsStart)
					active.Add(boundary.RunIndex);
				else
					active.Remove(boundary.RunIndex);
			}

			if (start < text.Length)
				blocks.Add(new AttributedTextBlock(text.Substring(start), null));

			return blocks;
		}
	}
}
