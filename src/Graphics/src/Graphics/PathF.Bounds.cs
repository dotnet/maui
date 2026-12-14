using System;
using System.Collections.Generic;
using System.Numerics;

namespace Microsoft.Maui.Graphics
{
	public partial class PathF
	{
		internal RectF GetBoundsByExtrema() => CalculateBounds(true, 0);

		private RectF CalculateBounds(bool analytical, float flatness)
		{
			var bounds = new BoundsAccumulator();
			var pointIndex = 0;
			var angleIndex = 0;
			var clockwiseIndex = 0;
			Span<PointF> curve = stackalloc PointF[4];

			foreach (var operation in _operations)
			{
				switch (operation)
				{
					case PathOperation.Move:
					case PathOperation.Line:
						bounds.Add(_points[pointIndex++]);
						break;
					case PathOperation.Quad:
						var start = _points[pointIndex - 1];
						var control = _points[pointIndex];
						var end = _points[pointIndex + 1];
						if (analytical)
						{
							AddQuadraticBounds(ref bounds, start, control, end);
						}
						else
						{
							curve[0] = start;
							curve[1] = new PointF(start.X + 2f * (control.X - start.X) / 3f, start.Y + 2f * (control.Y - start.Y) / 3f);
							curve[2] = new PointF(end.X + 2f * (control.X - end.X) / 3f, end.Y + 2f * (control.Y - end.Y) / 3f);
							curve[3] = end;
							FlattenCubicSegment(curve, flatness, ref bounds);
						}
						pointIndex += 2;
						break;
					case PathOperation.Cubic:
						for (var i = 0; i < 4; i++)
							curve[i] = _points[pointIndex - 1 + i];
						if (analytical)
							AddCubicBounds(ref bounds, curve);
						else
							FlattenCubicSegment(curve, flatness, ref bounds);
						pointIndex += 3;
						break;
					case PathOperation.Arc:
						var topLeft = _points[pointIndex++];
						var bottomRight = _points[pointIndex++];
						var startAngle = _arcAngles[angleIndex++];
						var endAngle = _arcAngles[angleIndex++];
						var clockwise = _arcClockwise[clockwiseIndex++];
						if (analytical)
							AddArcBounds(ref bounds, topLeft, bottomRight, startAngle, endAngle, clockwise);
						else
						{
							var arc = new ArcFlattener(topLeft.X, topLeft.Y, bottomRight.X - topLeft.X, bottomRight.Y - topLeft.Y,
								startAngle, endAngle, clockwise);
							arc.AddFlattenedBounds(ref bounds, flatness);
						}
						break;
					case PathOperation.Close:
						break;
					default:
						throw new ArgumentOutOfRangeException();
				}
			}

			return bounds.Bounds;
		}

		private static void AddArcBounds(ref BoundsAccumulator bounds, PointF topLeft, PointF bottomRight, double startAngle, double endAngle, bool clockwise)
		{
			// Preserve whole revolutions before normalizing the endpoints.
			if (Math.Abs(endAngle - startAngle) >= 360)
			{
				bounds.Add(topLeft);
				bounds.Add(bottomRight);
				return;
			}

			var start = NormalizeAngle(startAngle);
			var end = NormalizeAngle(endAngle);
			var sweep = NormalizeAngle(clockwise ? start - end : end - start);
			var rx = ((double)bottomRight.X - topLeft.X) / 2;
			var ry = ((double)bottomRight.Y - topLeft.Y) / 2;
			var cx = topLeft.X + rx;
			var cy = topLeft.Y + ry;

			bounds.Add(PointAtAngle(start));
			bounds.Add(PointAtAngle(end));
			for (var angle = 0; angle < 360; angle += 90)
			{
				var distance = NormalizeAngle(clockwise ? start - angle : angle - start);
				if (distance <= sweep)
					bounds.Add(PointAtAngle(angle));
			}

			PointF PointAtAngle(double angle)
			{
				return angle switch
				{
					0 => new PointF(bottomRight.X, (float)cy),
					90 => new PointF((float)cx, topLeft.Y),
					180 => new PointF(topLeft.X, (float)cy),
					270 => new PointF((float)cx, bottomRight.Y),
					_ => new PointF((float)(cx + rx * Math.Cos(GeometryUtil.DegreesToRadians(angle))),
						(float)(cy - ry * Math.Sin(GeometryUtil.DegreesToRadians(angle)))),
				};
			}

			static double NormalizeAngle(double angle)
			{
				angle %= 360;
				return angle < 0 ? angle + 360 : angle;
			}
		}

		private static void FlattenCubicSegment<TSink>(ReadOnlySpan<PointF> curve, double flatness, ref TSink sink)
			where TSink : struct, IPointSink
		{
			Span<Vector2> vectors = stackalloc Vector2[4];
			double rCurve = 0;
			for (var i = 1; i <= 2; i++)
			{
				var r = ((AsVector(curve[i - 1]) + AsVector(curve[i + 1])) * 0.5f - AsVector(curve[i])).Length();
				if (r > rCurve)
					rCurve = r;
			}

			if (rCurve <= 0.5 * flatness)
			{
				sink.Add(curve[3]);
				return;
			}

			var count = Math.Min((int)Math.Sqrt(rCurve / flatness) + 3, 1000);
			var d = 1f / count;
			vectors[0] = AsVector(curve[0]);
			for (var i = 1; i <= 3; i++)
			{
				var t = i * d;
				var s = 1f - t;
				var v0 = s * AsVector(curve[0]) + t * AsVector(curve[1]);
				var v1 = s * AsVector(curve[1]) + t * AsVector(curve[2]);
				var v2 = s * AsVector(curve[2]) + t * AsVector(curve[3]);
				v0 = s * v0 + t * v1;
				v1 = s * v1 + t * v2;
				vectors[i] = s * v0 + t * v1;
				sink.Add(new PointF(vectors[i].X, vectors[i].Y));
			}

			for (var i = 1; i <= 3; i++)
				for (var k = 0; k <= 3 - i; k++)
					vectors[k] = vectors[k + 1] - vectors[k];

			for (var i = 4; i <= count; i++)
			{
				for (var k = 1; k <= 3; k++)
					vectors[k] += vectors[k - 1];
				sink.Add(new PointF(vectors[3].X, vectors[3].Y));
			}
		}

		private static Vector2 AsVector(PointF point) => new Vector2(point.X, point.Y);

		private static void AddQuadraticBounds(ref BoundsAccumulator bounds, PointF start, PointF control, PointF end)
		{
			bounds.Add(start);
			bounds.Add(end);
			AddQuadraticExtremum(ref bounds, start, control, end, start.X, control.X, end.X);
			AddQuadraticExtremum(ref bounds, start, control, end, start.Y, control.Y, end.Y);
		}

		private static void AddQuadraticExtremum(ref BoundsAccumulator bounds, PointF start, PointF control, PointF end, double p0, double p1, double p2)
		{
			var denominator = p0 - 2 * p1 + p2;
			if (denominator == 0)
				return;

			var t = (p0 - p1) / denominator;
			if (t > 0 && t < 1)
			{
				var s = 1 - t;
				bounds.Add(new PointF((float)(s * s * start.X + 2 * s * t * control.X + t * t * end.X),
					(float)(s * s * start.Y + 2 * s * t * control.Y + t * t * end.Y)));
			}
		}

		private static void AddCubicBounds(ref BoundsAccumulator bounds, ReadOnlySpan<PointF> curve)
		{
			bounds.Add(curve[0]);
			bounds.Add(curve[3]);
			AddCubicExtrema(ref bounds, curve, curve[0].X, curve[1].X, curve[2].X, curve[3].X);
			AddCubicExtrema(ref bounds, curve, curve[0].Y, curve[1].Y, curve[2].Y, curve[3].Y);
		}

		private static void AddCubicExtrema(ref BoundsAccumulator bounds, ReadOnlySpan<PointF> curve, double p0, double p1, double p2, double p3)
		{
			var a = -p0 + 3 * p1 - 3 * p2 + p3;
			var b = 2 * (p0 - 2 * p1 + p2);
			var c = p1 - p0;
			if (a == 0)
			{
				if (b != 0)
					AddCubicExtremum(ref bounds, curve, -c / b);
				return;
			}

			var discriminant = b * b - 4 * a * c;
			if (discriminant < 0)
				return;

			var q = -0.5 * (b + (b < 0 ? -1 : 1) * Math.Sqrt(discriminant));
			if (q == 0)
			{
				AddCubicExtremum(ref bounds, curve, -b / (2 * a));
			}
			else
			{
				AddCubicExtremum(ref bounds, curve, q / a);
				AddCubicExtremum(ref bounds, curve, c / q);
			}
		}

		private static void AddCubicExtremum(ref BoundsAccumulator bounds, ReadOnlySpan<PointF> curve, double t)
		{
			if (!(t > 0 && t < 1))
				return;

			var s = 1 - t;
			bounds.Add(new PointF(
				(float)(s * s * s * curve[0].X + 3 * s * s * t * curve[1].X + 3 * s * t * t * curve[2].X + t * t * t * curve[3].X),
				(float)(s * s * s * curve[0].Y + 3 * s * s * t * curve[1].Y + 3 * s * t * t * curve[2].Y + t * t * t * curve[3].Y)));
		}

		internal interface IPointSink
		{
			void Add(PointF point);
		}

		private readonly struct ListPointSink : IPointSink
		{
			private readonly List<PointF> _points;

			internal ListPointSink(List<PointF> points) => _points = points;

			public void Add(PointF point) => _points.Add(point);
		}

		internal struct BoundsAccumulator : IPointSink
		{
			private bool _hasPoint;
			private float _left;
			private float _top;
			private float _right;
			private float _bottom;

			internal RectF Bounds => _hasPoint ? new RectF(_left, _top, _right - _left, _bottom - _top) : default;

			public void Add(PointF point)
			{
				if (!_hasPoint)
				{
					_left = _right = point.X;
					_top = _bottom = point.Y;
					_hasPoint = true;
					return;
				}

				if (point.X < _left)
					_left = point.X;
				if (point.Y < _top)
					_top = point.Y;
				if (point.X > _right)
					_right = point.X;
				if (point.Y > _bottom)
					_bottom = point.Y;
			}
		}
	}
}
