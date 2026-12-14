using System;
using System.Globalization;

namespace Microsoft.Maui.Graphics
{
	/// <summary>
	/// Provides functionality for constructing path objects from string definitions.
	/// </summary>
	public class PathBuilder
	{
		/// <summary>
		/// Builds a path from a string definition.
		/// </summary>
		/// <param name="definition">The string definition of the path using SVG-like path commands.</param>
		/// <returns>A new <see cref="PathF"/> object representing the defined path.</returns>
		/// <remarks>Returns an empty path if the definition is null or empty.</remarks>
		public static PathF Build(string definition)
		{
			if (string.IsNullOrEmpty(definition))
				return new PathF();

			var pathBuilder = new PathBuilder();
			var path = pathBuilder.BuildPath(definition);
			return path;
		}

		private string _definition;
		private int _position;
		private int _tokenStart = -1;
		private int _tokenLength;
		private bool _closeWhenDone;
		private char _lastCommand = '~';
		private PointF? _lastCurveControlPoint;
		private PointF? _lastMoveTo;

		private PathF _path;
		private PointF? _relativePoint;

		private bool NextBoolValue => NextToken().SequenceEqual("1");

		private float NextValue
		{
			get
			{
				var token = NextToken();
				try
				{
					return ParseFloat(token);
				}
				catch (Exception exc)
				{
					throw new Exception("Error parsing a path value.", exc);
				}
			}
		}

		/// <summary>
		/// Parses a string value as a float using invariant culture.
		/// </summary>
		/// <param name="value">The string representation of a number.</param>
		/// <returns>The float value parsed from the string.</returns>
		/// <exception cref="Exception">Thrown when the string cannot be parsed as a float.</exception>
		/// <remarks>Handles special cases like Illustrator's malformed number formats (e.g., "5.96.88").</remarks>
		public static float ParseFloat(string value) => ParseFloat(value.AsSpan());

		private static float ParseFloat(ReadOnlySpan<char> value)
		{
			if (float.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var number))
			{
				return number;
			}

			// Note: Illustrator will sometimes export numbers that look like "5.96.88", so we need to be able to handle them
			int firstDot = value.IndexOf('.');
			if (firstDot >= 0)
			{
				int secondDot = value.Slice(firstDot + 1).IndexOf('.');
				if (secondDot >= 0
					&& float.TryParse(value.Slice(0, firstDot + 1 + secondDot), NumberStyles.Any, CultureInfo.InvariantCulture, out number))
				{
					return number;
				}
			}

			const int MaxStackLength = 256;
			Span<char> buffer = value.Length <= MaxStackLength ? stackalloc char[MaxStackLength] : new char[value.Length];
			int length = 0;
			foreach (char c in value)
			{
				if (char.IsDigit(c) || c == '.' || c == '-')
				{
					buffer[length++] = c;
				}
			}

			if (float.TryParse(buffer.Slice(0, length), NumberStyles.Any, CultureInfo.InvariantCulture, out number))
			{
				return number;
			}

			throw new Exception($"Error parsing {value.ToString()} as a float.");
		}

		/// <summary>
		/// Builds a path from a string definition.
		/// </summary>
		/// <param name="pathAsString">The string definition of the path using SVG-like path commands.</param>
		/// <returns>A <see cref="PathF"/> object representing the defined path.</returns>
		/// <exception cref="Exception">Thrown when there's an error parsing the path commands.</exception>
		public PathF BuildPath(string pathAsString)
		{
			try
			{
				_lastCommand = '~';
				_lastCurveControlPoint = null;
				_path = null;
				_relativePoint = new PointF(0, 0);
				_closeWhenDone = false;

#if DEBUG_PATH
				System.Diagnostics.Debug.WriteLine(pathAsString);
#endif
				if (pathAsString.Contains("Infinity", StringComparison.Ordinal))
				{
					pathAsString = pathAsString.Replace("Infinity", "0", StringComparison.Ordinal);
				}

				_definition = pathAsString;
				_position = 0;
				_tokenStart = -1;

				while (TryPeekToken(out var token))
				{
					if (_path == null)
					{
						_path = new PathF();
					}

					var firstLetter = token[0];

					if (IsCommand(firstLetter))
					{
						_tokenStart = -1;
						HandleCommand(firstLetter);
					}
					else
					{
						HandleCommand(_lastCommand);
					}
				}

				if (_path != null && !_path.Closed)
				{
					if (_closeWhenDone)
					{
						_path.Close();
					}
				}
			}
			catch (Exception exc)
			{
				System.Diagnostics.Debug.WriteLine("=== An error occurred parsing the path. ===", exc);
				System.Diagnostics.Debug.WriteLine(pathAsString);
#if DEBUG
				throw;
#endif
			}
			finally
			{
				_definition = null;
			}

			return _path;
		}

		private static bool IsSeparator(char c) =>
			c == ' ' || c == '\r' || c == '\n' || c == '\t' || c == ',';

		private ReadOnlySpan<char> NextToken()
		{
			if (!TryPeekToken(out var token))
			{
				throw new InvalidOperationException("Stack empty.");
			}

			_tokenStart = -1;
			return token;
		}

		/// <summary>
		/// Returns the next token without consuming it. Tokens are separated by whitespace or commas.
		/// Every letter is a token of its own, and a '-' always starts a new token, except when it
		/// directly follows an exponent marker ('e' or 'E') inside a number.
		/// </summary>
		private bool TryPeekToken(out ReadOnlySpan<char> token)
		{
			if (_tokenStart < 0)
			{
				var definition = _definition;
				int i = _position;
				while (i < definition.Length && IsSeparator(definition[i]))
				{
					i++;
				}

				if (i >= definition.Length)
				{
					_position = i;
					token = default;
					return false;
				}

				int start = i++;
				if (!char.IsLetter(definition[start]))
				{
					while (i < definition.Length)
					{
						char c = definition[i];
						if (IsSeparator(c) || c == '-')
						{
							break;
						}

						if (char.IsLetter(c))
						{
							if ((c == 'e' || c == 'E') && i + 1 < definition.Length && definition[i + 1] == '-')
							{
								i += 2;
								continue;
							}

							break;
						}

						i++;
					}
				}

				_tokenStart = start;
				_tokenLength = i - start;
				_position = i;
			}

			token = _definition.AsSpan(_tokenStart, _tokenLength);
			return true;
		}

		private bool IsCommand(char firstLetter)
		{
			if (char.IsDigit(firstLetter))
				return false;

			if (firstLetter == '.')
				return false;

			if (firstLetter == '-')
				return false;

			if (firstLetter == 'e' || firstLetter == 'E')
				return false;

			return true;
		}

		private void HandleCommand(char command, char? previousCommand = null)
		{
			if (command == 'M')
			{
				MoveTo(false);
			}
			else if (command == 'm')
			{
				MoveTo(true);
				if (_lastCommand == '~')
				{
					command = 'm';
				}
			}
			else if (command == 'z' || command == 'Z')
			{
				ClosePath();
			}
			else if (command == 'L')
			{
				LineTo(false);
			}
			else if (command == 'l')
			{
				LineTo(true);
			}
			else if (command == 'Q')
			{
				QuadTo(false);
			}
			else if (command == 'q')
			{
				QuadTo(true);
			}
			else if (command == 'T')
			{
				ReflectiveQuadTo(false, previousCommand);
			}
			else if (command == 't')
			{
				ReflectiveQuadTo(true, previousCommand);
			}
			else if (command == 'C')
			{
				CurveTo(false);
			}
			else if (command == 'c')
			{
				CurveTo(true);
			}
			else if (command == 'S')
			{
				SmoothCurveTo(false);
			}
			else if (command == 's')
			{
				SmoothCurveTo(true);
			}
			else if (command == 'A')
			{
				ArcTo(false);
			}
			else if (command == 'a')
			{
				ArcTo(true);
			}
			else if (command == 'H')
			{
				HorizontalLineTo(false);
			}
			else if (command == 'h')
			{
				HorizontalLineTo(true);
			}
			else if (command == 'V')
			{
				VerticalLineTo(false);
			}
			else if (command == 'v')
			{
				VerticalLineTo(true);
			}
			else
			{
				System.Diagnostics.Debug.WriteLine("Don't know how to handle the path command: " + command);
			}

			if (!(command == 'C' || command == 'c' || command == 's' || command == 'S'))
			{
				_lastCurveControlPoint = null;
			}

			_lastCommand = command;
		}

		private void ClosePath()
		{
			_path.Close();
			_relativePoint = _lastMoveTo;

			/*int vSegments = path.SegmentCount;
		 if (vSegments >= 2)
		 {
			if (path.GetSegmentType(vSegments-2) == PathOperation.MOVE_TO && path.GetSegmentType(vSegments-1) == PathOperation.CLOSE)
			{
			   path.RemoveAllSegmentsAfter(vSegments-2);
			}
		 }*/
		}

		private void MoveTo(bool isRelative)
		{
			if (_path.SubPathCount == 1)
			{
				if (_path.FirstPoint.Equals(_path.LastPoint))
				{
					_closeWhenDone = true;
				}
			}

			var xOffset = NextValue;
			var yOffset = NextValue;
			var point = NewPoint(xOffset, yOffset, isRelative, true);
			_path.MoveTo(point);
			_lastMoveTo = point;
		}

		private void LineTo(bool isRelative)
		{
			var point = NewPoint(NextValue, NextValue, isRelative, true);
			_path.LineTo(point);
		}

		private void HorizontalLineTo(bool isRelative)
		{
			var point = NewHorizontalPoint(NextValue, isRelative, true);
			_path.LineTo(point);
		}

		private void VerticalLineTo(bool isRelative)
		{
			var point = NewVerticalPoint(NextValue, isRelative, true);
			_path.LineTo(point);
		}

		private void CurveTo(bool isRelative)
		{
			var point1 = NewPoint(NextValue, NextValue, isRelative, false);
			float x = NextValue;
			float y = NextValue;

			if (!TryPeekToken(out var nextToken))
			{
				throw new InvalidOperationException("Stack empty.");
			}

			bool isQuad = char.IsLetter(nextToken[0]);
			var point2 = NewPoint(x, y, isRelative, isQuad);

			if (isQuad)
			{
				_path.QuadTo(point1, point2);
				_lastCurveControlPoint = point1;
			}
			else
			{
				var point3 = NewPoint(NextValue, NextValue, isRelative, true);
				_path.CurveTo(point1, point2, point3);
				_lastCurveControlPoint = point2;
				//System.Diagnostics.Debug.WriteLine($"CurveTo({point1.X},{point1.Y},{point2.X},{point2.Y},{point3.X},{point3.Y})");
			}
		}

		private void QuadTo(bool isRelative)
		{
			var point1 = NewPoint(NextValue, NextValue, isRelative, false);
			var point2 = NewPoint(NextValue, NextValue, isRelative, true);
			_lastCurveControlPoint = point1;
			_path.QuadTo(point1, point2);
		}

		private void ReflectiveQuadTo(bool isRelative, char? previousCommand)
		{
			var lastPoint = _path.LastPoint;
			var point1 = lastPoint;
			var lastCurveControlPoint = _lastCurveControlPoint ?? default;
			switch (previousCommand)
			{
				case 'Q':
				case 'q':
				case 'T':
				case 't':
					var dx = lastPoint.X - lastCurveControlPoint.X;
					var dy = lastPoint.Y - lastCurveControlPoint.Y;
					point1 = point1.Offset(dx, dy);
					break;
			}
			var point2 = NewPoint(NextValue, NextValue, isRelative, true);
			_lastCurveControlPoint = point1;
			_path.QuadTo(point1, point2);
		}

		private void SmoothCurveTo(bool isRelative)
		{
			PointF? point1 = null;
			var point2 = NewPoint(NextValue, NextValue, isRelative, false);

			// ReSharper disable ConvertIfStatementToNullCoalescingExpression
			if (_lastCurveControlPoint == null && _relativePoint != null)
			{
				// ReSharper restore ConvertIfStatementToNullCoalescingExpression
				point1 = GeometryUtil.GetOppositePoint((PointF)_relativePoint, point2);
			}
			else if (_relativePoint != null && _lastCurveControlPoint != null)
			{
				point1 = GeometryUtil.GetOppositePoint((PointF)_relativePoint, (PointF)_lastCurveControlPoint);
			}

			var point3 = NewPoint(NextValue, NextValue, isRelative, true);
			if (point1 != null)
				_path.CurveTo((PointF)point1, point2, point3);
			_lastCurveControlPoint = point2;
		}

		private void ArcTo(bool isRelative)
		{
			var startPoint = _relativePoint ?? default;

			var rx = NextValue;
			var ry = NextValue;

			var r = NextValue;
			var largeArcFlag = NextBoolValue;
			var sweepFlag = NextBoolValue;
			var endPoint = NewPoint(NextValue, NextValue, isRelative, false);

			var arcPath = new PathF(startPoint);
			arcPath.SVGArcTo(rx, ry, r, largeArcFlag, sweepFlag, endPoint.X, endPoint.Y, startPoint.X, startPoint.Y);

			for (int s = 0; s < arcPath.OperationCount; s++)
			{
				var segmentType = arcPath.GetSegmentType(s);
				var pointsInSegment = arcPath.GetPointsForSegment(s);

				if (segmentType == PathOperation.Move)
				{
					// do nothing
				}
				else if (segmentType == PathOperation.Line)
				{
					_path.LineTo(pointsInSegment[0]);
				}
				else if (segmentType == PathOperation.Cubic)
				{
					_path.CurveTo(pointsInSegment[0], pointsInSegment[1], pointsInSegment[2]);
				}
				else if (segmentType == PathOperation.Quad)
				{
					_path.QuadTo(pointsInSegment[0], pointsInSegment[1]);
				}
			}

			_relativePoint = _path.LastPoint;
		}

		private PointF NewPoint(float x, float y, bool isRelative, bool isReference)
		{
			PointF point = default;

			if (isRelative && _relativePoint != null)
			{
				point = new PointF(((PointF)_relativePoint).X + x, ((PointF)_relativePoint).Y + y);
			}
			else
			{
				point = new PointF(x, y);
			}

			// If this is the reference point, we want to store the location before
			// we translate it into the final coordinates.  This way, future relative
			// points will start from an un-translated position.
			if (isReference)
			{
				_relativePoint = point;
			}

			return point;
		}

		private PointF NewVerticalPoint(float y, bool isRelative, bool isReference)
		{
			PointF point = default;

			if (isRelative && _relativePoint != null)
			{
				point = new PointF(((PointF)_relativePoint).X, ((PointF)_relativePoint).Y + y);
			}
			else if (_relativePoint != null)
			{
				point = new PointF(((PointF)_relativePoint).X, y);
			}

			// If this is the reference point, we want to store the location before
			// we translate it into the final coordinates.  This way, future relative
			// points will start from an un-translated position.
			if (isReference)
			{
				_relativePoint = point;
			}

			return point;
		}

		private PointF NewHorizontalPoint(float x, bool isRelative, bool isReference)
		{
			PointF point = default;

			if (isRelative && _relativePoint != null)
			{
				point = new PointF(((PointF)_relativePoint).X + x, ((PointF)_relativePoint).Y);
			}
			else if (_relativePoint != null)
			{
				point = new PointF(x, ((PointF)_relativePoint).Y);
			}

			// If this is the reference point, we want to store the location before
			// we translate it into the final coordinates.  This way, future relative
			// points will start from an un-translated position.
			if (isReference)
			{
				_relativePoint = point;
			}

			return point;
		}
	}
}
