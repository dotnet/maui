using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Microsoft.Maui
{
	internal readonly struct SliderSteps
	{
		readonly ISteppedSlider _slider;
		readonly double _minimum;
		readonly double _maximum;
		readonly double _width;

		SliderSteps(ISteppedSlider slider, double minimum, double maximum, double width)
		{
			_slider = slider;
			_minimum = minimum;
			_maximum = maximum;
			_width = width;
		}

		internal static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

		internal static bool TryCreate(ISlider slider, out SliderSteps steps)
		{
			if (slider is ISteppedSlider { StepSize: double width } stepped &&
				IsFinite(slider.Minimum) && IsFinite(slider.Maximum) && slider.Minimum <= slider.Maximum)
			{
				steps = new(stepped, slider.Minimum, slider.Maximum, width);
				return true;
			}

			steps = default;
			return false;
		}

		internal static bool TryMove(ISlider? slider, int direction)
		{
			if (slider is not ISteppedSlider stepped || !TryCreate(stepped, out var steps))
				return false;

			stepped.SetStepValue(steps.Adjacent(stepped.Value, direction), steps);
			return true;
		}

		internal void ApplyInput(IElementHandler? handler, double value)
		{
			double previous = _slider.Value;
			_slider.SetStepValue(value, this);

			// A managed Value change maps automatically. Otherwise correct the native position explicitly.
			if (_slider.Value == previous && handler is not null && handler.VirtualView == _slider)
				handler.UpdateValue(nameof(ISlider.Value));
		}

		internal bool MatchesExactGrid(ISteppedSlider slider) =>
			ReferenceEquals(_slider, slider) && NeedsExactArithmetic(_maximum - _minimum) &&
			_minimum == slider.Minimum && _maximum == slider.Maximum && _width == slider.StepSize;

		internal double Position(double value)
		{
			if (value <= _minimum)
				return 0;
			if (value >= _maximum)
				return 1;
			double span = _maximum - _minimum;
			return IsFinite(span)
				? (value - _minimum) / span
				: (value * .5 - _minimum * .5) / (_maximum * .5 - _minimum * .5);
		}

		internal double AtPosition(double position)
		{
			if (position <= 0)
				return _minimum;
			if (position >= 1)
				return _maximum;
			double span = _maximum - _minimum;
			double value = IsFinite(span)
				? _minimum + position * span
				: (1 - position) * _minimum + position * _maximum;
			return Snap(value);
		}

		bool NeedsExactArithmetic(double span) =>
			span / _width > (1L << 48) ||
			_width < Math.Max(Math.Abs(_minimum), Math.Abs(_maximum)) / (1L << 49);

		ExactGrid GetExactGrid()
		{
			var cache = ExactGrid.Cache;
			if (!cache.TryGetValue(_slider, out var grid) || !grid.Matches(_minimum, _maximum, _width))
			{
				grid = new(_minimum, _maximum, _width);
				cache.AddOrUpdate(_slider, grid);
			}

			return grid;
		}

		double Stop(double index) => Math.Min(_maximum, _minimum + index * _width);

		internal double Snap(double value)
		{
			if (value <= _minimum)
				return _minimum;
			if (value >= _maximum)
				return _maximum;
			if (double.IsNaN(value))
				return _minimum;

			double span = _maximum - _minimum;
			if (NeedsExactArithmetic(span))
				return GetExactGrid().Snap(value);

			double index = Math.Floor((value - _minimum) / _width);
			double lower = Stop(index);
			double upper = Stop(index + 1);
			return value - lower < upper - value ? lower : upper;
		}

		double Adjacent(double value, int direction)
		{
			if ((direction > 0 && value >= _maximum) || (direction < 0 && value <= _minimum))
				return value;

			double span = _maximum - _minimum;
			if (NeedsExactArithmetic(span))
				return GetExactGrid().Adjacent(value, direction);

			double index = Math.Round((value - _minimum) / _width);
			if (direction < 0 && value == _maximum)
			{
				index = Math.Floor(span / _width);
				return Stop(index) < value ? Stop(index) : Stop(index - 1);
			}

			return Stop(Math.Max(0, index + direction));
		}

		// In the dense/overflowing case, use exact integer multiples of the smallest positive double.
		sealed class ExactGrid(double minimum, double maximum, double width)
		{
			internal static readonly ConditionalWeakTable<ISteppedSlider, ExactGrid> Cache = new();

			readonly BigInteger _min = Units(minimum);
			readonly BigInteger _max = Units(maximum);
			readonly BigInteger _step = Units(width);

			internal bool Matches(double min, double max, double step) =>
				minimum == min && maximum == max && width == step;

			internal double Snap(double value)
			{
				var request = Units(value);
				var lower = request - (request - _min) % _step;
				var upper = BigInteger.Min(lower + _step, _max);
				return FromUnits(request - lower < upper - request ? lower : upper);
			}

			internal double Adjacent(double value, int direction)
			{
				var current = Units(value);
				long bits = BitConverter.DoubleToInt64Bits(value);
				double neighbor = value == 0
					? direction * double.Epsilon
					: BitConverter.Int64BitsToDouble(bits + (value > 0 ? direction : -direction));
				var threshold = current + Units(neighbor) - 2 * _min;
				var index = BigInteger.DivRem(threshold, 2 * _step, out var remainder);
				if (direction > 0 && remainder > 0)
					index++;
				var next = FromUnits(Clamp(_min + index * _step));
				return next != value ? next : FromUnits(Clamp(_min + (index + direction) * _step));
			}

			BigInteger Clamp(BigInteger value) => BigInteger.Max(_min, BigInteger.Min(_max, value));

			static BigInteger Units(double value)
			{
				long bits = BitConverter.DoubleToInt64Bits(value);
				int exponent = (int)((bits >> 52) & 0x7ff);
				long mantissa = bits & ((1L << 52) - 1);
				if (exponent != 0)
					mantissa |= 1L << 52;
				BigInteger units = new BigInteger(mantissa) << Math.Max(0, exponent - 1);
				return bits < 0 ? -units : units;
			}

			static double FromUnits(BigInteger value)
			{
				BigInteger magnitude = BigInteger.Abs(value);
				int bitLength = (int)magnitude.GetBitLength();
				int shift = Math.Max(0, bitLength - 53);
				var mantissa = magnitude >> shift;
				if (shift > 0)
				{
					var midpoint = BigInteger.One << (shift - 1);
					var remainder = magnitude - (mantissa << shift);
					if (remainder > midpoint || (remainder == midpoint && !mantissa.IsEven))
						mantissa++;
				}
				if (mantissa == (1L << 53))
				{
					mantissa >>= 1;
					shift++;
				}

				long bits = (long)mantissa;
				if (bits >= (1L << 52))
					bits += (long)shift << 52;
				return BitConverter.Int64BitsToDouble(value.Sign < 0 ? bits | long.MinValue : bits);
			}
		}
	}
}
