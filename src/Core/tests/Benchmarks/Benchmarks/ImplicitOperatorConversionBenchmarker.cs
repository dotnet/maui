using System;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// Measures conversions that fall back to implicit operators found via reflection
	/// (e.g. Color to Brush when a style binds a Color to Border.Stroke).
	/// </summary>
	[MemoryDiagnoser]
	public class ImplicitOperatorConversionBenchmarker
	{
		static readonly object RedColor = Colors.Red;
		static readonly object BlueColor = Colors.Blue;
		static readonly object Ten = 10.0;

		Border _border;
		bool _toggle;

		[GlobalSetup]
		public void GlobalSetup()
		{
			_border = new Border();
		}

		[Benchmark]
		public object ColorToBrush()
		{
			TypeConversionHelper.TryConvert(RedColor, typeof(Brush), out var result);
			return result;
		}

		[Benchmark]
		public object DoubleToThickness()
		{
			TypeConversionHelper.TryConvert(Ten, typeof(Thickness), out var result);
			return result;
		}

		[Benchmark]
		public bool NoOperator()
			=> TypeConversionHelper.TryConvert(RedColor, typeof(Thickness), out _);

		[Benchmark]
		public void SetBorderStrokeColor()
		{
			_toggle = !_toggle;
			_border.SetValue(Border.StrokeProperty, _toggle ? RedColor : BlueColor);
		}
	}
}
