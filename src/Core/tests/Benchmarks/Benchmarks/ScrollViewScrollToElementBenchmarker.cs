using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// Measures resolving a ScrollToAsync(element) target: the element's offset is accumulated
	/// over every ancestor between it and the ScrollView.
	/// </summary>
	[MemoryDiagnoser]
	public class ScrollViewScrollToElementBenchmarker
	{
		ScrollView _scrollView;
		VisualElement _target;

		[Params(1, 4, 16)]
		public int Depth { get; set; }

		[GlobalSetup]
		public void Setup()
		{
			_target = new BoxView();
			_target.Frame = new Rect(5, 40, 100, 50);

			View content = (View)_target;
			for (int i = 0; i < Depth - 1; i++)
			{
				var layout = new VerticalStackLayout { Children = { content } };
				layout.Frame = new Rect(1, 10, 100, 1000);
				content = layout;
			}

			_scrollView = new ScrollView { Content = content };
			_scrollView.Frame = new Rect(0, 0, 100, 300);
		}

		[Benchmark]
		public Point GetScrollPositionForElement() =>
			_scrollView.GetScrollPositionForElement(_target, ScrollToPosition.Start);
	}
}
