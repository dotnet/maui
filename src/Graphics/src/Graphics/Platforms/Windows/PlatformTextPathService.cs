// The standalone Win2D package is deprecated in favor of Microsoft.Maui.Graphics, so it does not get this API.
#if !MAUI_GRAPHICS_WIN2D
#nullable enable
using System;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;

namespace Microsoft.Maui.Graphics.Platform
{
	/// <summary>
	/// A Windows implementation of <see cref="ITextPathService"/> based on Win2D text layout geometry.
	/// </summary>
	/// <remarks>
	/// Fonts are resolved by family name with the same rules as <see cref="PlatformCanvas"/>.
	/// Use the service registered in a .NET MAUI app to resolve <c>ConfigureFonts</c> aliases.
	/// </remarks>
	public sealed class PlatformTextPathService : ITextPathService
	{
		/// <inheritdoc/>
		public PathF GetTextPath(string? text, IFont? font, float fontSize, TextPathOrigin origin = TextPathOrigin.TopLeft)
		{
			var line = TextPathText.Prepare(text, fontSize, origin);
			if (line.Length == 0)
				return new PathF();

			using var format = (font ?? Graphics.Font.Default).ToCanvasTextFormat(fontSize);
			return CreateTextPath(line, format, origin);
		}

		/// <summary>Converts a prepared, non-empty single line. The caller keeps ownership of <paramref name="format"/>.</summary>
		internal static PathF CreateTextPath(string line, CanvasTextFormat format, TextPathOrigin origin)
		{
			format.WordWrapping = CanvasWordWrapping.NoWrap;

			// The shared device is owned by Win2D and must not be disposed.
			var device = CanvasDevice.GetSharedDevice();

			// Left alignment keeps a huge layout width from shifting the line; NoWrap keeps it on one line.
			using var textLayout = new CanvasTextLayout(device, line, format, float.MaxValue, float.MaxValue)
			{
				HorizontalAlignment = CanvasHorizontalAlignment.Left,
				VerticalAlignment = CanvasVerticalAlignment.Top,
			};

			var offsetY = 0f;
			if (origin == TextPathOrigin.Baseline)
			{
				var lineMetrics = textLayout.LineMetrics;
				if (lineMetrics.Length > 0)
					offsetY = -lineMetrics[0].Baseline;
			}

			using var geometry = CanvasGeometry.CreateText(textLayout);

			// Reduce the geometry to lines and cubic Béziers, which map directly onto PathF segments.
			using var simplified = geometry.Simplify(CanvasGeometrySimplification.CubicsAndLines);

			var path = new PathF();
			simplified.SendPathTo(new PathFReceiver(path, offsetY));
			return path;
		}

		sealed partial class PathFReceiver : ICanvasPathReceiver
		{
			readonly PathF _path;
			readonly float _offsetY;

			public PathFReceiver(PathF path, float offsetY)
			{
				_path = path;
				_offsetY = offsetY;
			}

			public void BeginFigure(Vector2 startPoint, CanvasFigureFill figureFill)
				=> _path.MoveTo(startPoint.X, startPoint.Y + _offsetY);

			public void AddLine(Vector2 endPoint)
				=> _path.LineTo(endPoint.X, endPoint.Y + _offsetY);

			public void AddQuadraticBezier(Vector2 controlPoint, Vector2 endPoint)
				=> _path.QuadTo(controlPoint.X, controlPoint.Y + _offsetY, endPoint.X, endPoint.Y + _offsetY);

			public void AddCubicBezier(Vector2 controlPoint1, Vector2 controlPoint2, Vector2 endPoint)
				=> _path.CurveTo(
					controlPoint1.X, controlPoint1.Y + _offsetY,
					controlPoint2.X, controlPoint2.Y + _offsetY,
					endPoint.X, endPoint.Y + _offsetY);

			// Simplify(CubicsAndLines) removes all arcs before calling this receiver.
			public void AddArc(Vector2 endPoint, float radiusX, float radiusY, float rotationAngle, CanvasSweepDirection sweepDirection, CanvasArcSize arcSize)
				=> throw new InvalidOperationException("Simplified text geometry unexpectedly contains an arc.");

			public void EndFigure(CanvasFigureLoop figureLoop)
			{
				if (figureLoop == CanvasFigureLoop.Closed)
					_path.Close();
			}

			public void SetFilledRegionDetermination(CanvasFilledRegionDetermination filledRegionDetermination)
			{
			}

			public void SetSegmentOptions(CanvasFigureSegmentOptions figureSegmentOptions)
			{
			}
		}
	}
}
#endif
