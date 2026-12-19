using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Benchmarks
{
	[MemoryDiagnoser]
	public class AttachedCollectionBenchmarker
	{
		Label _styledLabel;
		Style _style;
		Label _inlineLabel;
		Behavior _inlineBehavior;

		[GlobalSetup]
		public void Setup()
		{
			_styledLabel = new Label();
			_style = new Style(typeof(Label)) { Behaviors = { new EmptyBehavior() } };
			_inlineLabel = new Label();
			_inlineBehavior = new EmptyBehavior();
			_inlineLabel.Behaviors.Add(_inlineBehavior);
		}

		[Benchmark]
		public void ApplyAndRemoveStyle()
		{
			_styledLabel.Style = _style;
			_styledLabel.Style = null;
		}

		[Benchmark]
		public void ClearAndRestoreInlineBehavior()
		{
			var behaviors = _inlineLabel.Behaviors;
			behaviors.Clear();
			behaviors.Add(_inlineBehavior);
		}

		sealed class EmptyBehavior : Behavior<Label>
		{
		}
	}
}
