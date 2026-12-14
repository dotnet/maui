using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// Flips the condition of an attached <see cref="Trigger"/> that has setters and enter/exit actions,
	/// i.e. the per-element, per-value-change path in TriggerBase.OnConditionChanged.
	/// </summary>
	[MemoryDiagnoser]
	public class TriggerBenchmarker
	{
		const int Iterations = 100;

		Label _label;

		[GlobalSetup]
		public void Setup()
		{
			var trigger = new Trigger(typeof(Label))
			{
				Property = VisualElement.IsEnabledProperty,
				Value = false,
				Setters =
				{
					new Setter { Property = VisualElement.OpacityProperty, Value = 0.5 },
					new Setter { Property = Label.TextColorProperty, Value = Colors.Gray },
				},
			};
			trigger.EnterActions.Add(new NoOpAction());
			trigger.ExitActions.Add(new NoOpAction());

			_label = new Label();
			_label.Triggers.Add(trigger);
		}

		[Benchmark]
		public void ToggleTriggerCondition()
		{
			var label = _label;
			for (int i = 0; i < Iterations; i++)
			{
				label.IsEnabled = false;
				label.IsEnabled = true;
			}
		}

		sealed class NoOpAction : TriggerAction<Label>
		{
			protected override void Invoke(Label sender)
			{
			}
		}
	}
}
