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

					start += length + 1;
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
			var nextIndex = text.Runs.Count;

			do
			{
				var run = text.Runs[index];

				// If the run is after the end index, then we can go ahead and return
				if (end <= run.Start)
					return Math.Min(index, nextIndex);

				if (run.Intersects(start, length))
				{
					var overlapStart = Math.Max(run.Start, start);
					var overlapEnd = Math.Min(run.GetEnd(), end);
					runs.Add(new AttributedTextRun(overlapStart - start, overlapEnd - overlapStart, run.Attributes));
				}

				// A run extending beyond this paragraph must be considered again for the next one.
				if (run.GetEnd() > end)
					nextIndex = Math.Min(index, nextIndex);

				index++;
			} while (index < text.Runs.Count);

			return nextIndex;
		}

		public static IList<AttributedTextBlock> CreateBlocks(this IAttributedText text)
		{
			if (text?.Text == null)
				return null;

			var blocks = new List<AttributedTextBlock>();

			var start = 0;
			var end = text.Text.Length;
			var runs = text.Runs;

			if (runs?.Count > 0)
			{
				if (NeedsAttributeRangeComposition(runs))
				{
					while (start < end)
					{
						var rangeEnd = GetAttributeRangeEnd(runs, start, end, out var attributes);
						blocks.Add(new AttributedTextBlock(text.Text.Substring(start, rangeEnd - start), attributes));
						start = rangeEnd;
					}

					return blocks;
				}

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
	}
}
