using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Benchmarks
{
	[MemoryDiagnoser]
	public class StateTriggerSelectionBenchmarker
	{
		VisualStateGroup _group;

		[Params(0, 1, 2)]
		public int ActiveTriggers { get; set; }

		[GlobalSetup]
		public void Setup()
		{
			_group = new VisualStateGroup
			{
				States =
				{
					new VisualState { Name = "First", StateTriggers = { new StateTrigger { IsActive = ActiveTriggers >= 1 } } },
					new VisualState { Name = "Second", StateTriggers = { new StateTrigger { IsActive = ActiveTriggers >= 2 } } },
				},
			};
		}

		[Benchmark]
		public VisualState GetActiveTrigger() => _group.GetActiveTrigger();
	}
}
