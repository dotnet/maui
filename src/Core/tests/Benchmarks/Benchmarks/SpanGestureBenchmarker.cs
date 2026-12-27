using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Handlers.Benchmarks;

[MemoryDiagnoser]
public class SpanGestureBenchmarker
{
	[Params(false, true)]
	public bool AddGestures { get; set; }

	[Benchmark]
	public Label AttachFormattedText()
	{
		var formatted = new FormattedString();
		for (int i = 0; i < 100; i++)
			formatted.Spans.Add(new Span { Text = "Text" });

		var label = new Label { FormattedText = formatted };
		if (AddGestures)
		{
			foreach (var span in formatted.Spans)
				span.GestureRecognizers.Add(new TapGestureRecognizer());
		}

		return label;
	}
}
