#nullable enable
using System;
using Android.Graphics;
using APath = Android.Graphics.Path;

namespace Microsoft.Maui.Graphics.Platform
{
	/// <summary>
	/// An Android implementation of <see cref="ITextPathService"/> based on the native <c>Paint.getTextPath</c> API.
	/// </summary>
	/// <remarks>
	/// Fonts are resolved with the same rules as <see cref="PlatformCanvas"/>; use the service registered in a .NET MAUI app
	/// to resolve <c>ConfigureFonts</c> aliases. On Android 14 (API 34) and later, outline curves are preserved.
	/// Earlier versions do not expose path segments, so outlines are approximated with line segments.
	/// </remarks>
	public sealed class PlatformTextPathService : ITextPathService
	{
		/// <inheritdoc/>
		public PathF GetTextPath(string? text, IFont? font, float fontSize, TextPathOrigin origin = TextPathOrigin.TopLeft)
		{
			var line = TextPathText.Prepare(text, fontSize, origin);
			if (line.Length == 0)
				return new PathF();

			// Typefaces can be shared (for example Typeface.Default), so they are not disposed here.
			return CreateTextPath(line, font?.ToTypeface() ?? Typeface.Default, fontSize, origin);
		}

		/// <summary>Converts a prepared, non-empty single line using an already resolved typeface.</summary>
		internal static PathF CreateTextPath(string line, Typeface? typeface, float fontSize, TextPathOrigin origin)
		{
			using var paint = new global::Android.Graphics.Paint(PaintFlags.AntiAlias) { TextSize = fontSize };
			paint.SetTypeface(typeface ?? Typeface.Default);

			// Paint.Ascent is negative, so the top of the line box is above the baseline.
			var baseline = origin == TextPathOrigin.TopLeft ? -paint.Ascent() : 0f;

			using var nativePath = new APath();
			paint.GetTextPath(line, 0, line.Length, 0f, baseline, nativePath);

			var path = new PathF();
			if (OperatingSystem.IsAndroidVersionAtLeast(34))
				AppendCurves(nativePath, path);
			else
				AppendFlattened(nativePath, path, fontSize);

			return path;
		}

		[System.Runtime.Versioning.SupportedOSPlatform("android34.0")]
		static void AppendCurves(APath source, PathF target)
		{
			using var iterator = source.PathIterator;
			var points = new float[8];
			var hasOpenFigure = false;
			PointF figureStart = default;

			while (iterator.HasNext)
			{
				var verb = (PathVerb)iterator.Next(points, 0);

				// Points include the current point at index 0-1 for every verb except Move.
				switch (verb)
				{
					case PathVerb.Move:
						figureStart = new PointF(points[0], points[1]);
						target.MoveTo(figureStart);
						hasOpenFigure = true;
						break;
					case PathVerb.Line:
						EnsureFigure(target, ref hasOpenFigure, figureStart);
						target.LineTo(points[2], points[3]);
						break;
					case PathVerb.Quad:
						EnsureFigure(target, ref hasOpenFigure, figureStart);
						target.QuadTo(points[2], points[3], points[4], points[5]);
						break;
					case PathVerb.Conic:
						EnsureFigure(target, ref hasOpenFigure, figureStart);
						AppendConic(target, points[0], points[1], points[2], points[3], points[4], points[5], points[6]);
						break;
					case PathVerb.Cubic:
						EnsureFigure(target, ref hasOpenFigure, figureStart);
						target.CurveTo(points[2], points[3], points[4], points[5], points[6], points[7]);
						break;
					case PathVerb.Close:
						if (hasOpenFigure)
						{
							target.Close();
							hasOpenFigure = false;
						}
						break;
					case PathVerb.Done:
						return;
				}
			}
		}

		// A segment that follows Close without an explicit Move continues from the start of the closed figure.
		static void EnsureFigure(PathF target, ref bool hasOpenFigure, PointF figureStart)
		{
			if (hasOpenFigure)
				return;

			target.MoveTo(figureStart);
			hasOpenFigure = true;
		}

		// Approximates a rational quadratic (conic) segment with a cubic. Exact when the weight is 1.
		static void AppendConic(PathF target, float x0, float y0, float cx, float cy, float x1, float y1, float weight)
		{
			var k = 4f * weight / (3f * (1f + weight));
			target.CurveTo(
				x0 + k * (cx - x0), y0 + k * (cy - y0),
				x1 + k * (cx - x1), y1 + k * (cy - y1),
				x1, y1);
		}

		static void AppendFlattened(APath source, PathF target, float fontSize)
		{
			// Sample roughly every 1/32 of an em, but never finer than half a unit.
			var step = Math.Max(0.5f, fontSize / 32f);
			var position = new float[2];

			using var measure = new PathMeasure(source, false);

			do
			{
				var length = measure.Length;
				if (length <= 0)
					continue;

				var isClosed = measure.IsClosed;
				var steps = Math.Max(isClosed ? 3 : 2, (int)Math.Ceiling(length / step));

				if (!measure.GetPosTan(0, position, null))
					throw new InvalidOperationException("Android could not measure the glyph contour.");
				target.MoveTo(position[0], position[1]);

				var lastSample = isClosed ? steps - 1 : steps;
				for (var i = 1; i <= lastSample; i++)
				{
					var distance = i == steps ? length : length * (i / (float)steps);
					if (!measure.GetPosTan(distance, position, null))
						throw new InvalidOperationException("Android could not measure the glyph contour.");
					target.LineTo(position[0], position[1]);
				}

				if (isClosed)
					target.Close();
			}
			while (measure.NextContour());
		}
	}
}
