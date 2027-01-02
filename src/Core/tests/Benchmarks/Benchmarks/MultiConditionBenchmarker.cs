using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// Toggles one child condition 100 times in each direction while another remains false,
	/// exercising MultiCondition's per-element condition-change path.
	/// </summary>
	[MemoryDiagnoser]
	public class MultiConditionBenchmarker
	{
		const int Iterations = 100;

		static readonly BindableProperty ConditionProperty = BindableProperty.Create("Condition", typeof(string), typeof(MockElement), null);
		static readonly BindableProperty OtherConditionProperty = BindableProperty.Create("OtherCondition", typeof(string), typeof(MockElement), null);

		MockElement _element;

		[GlobalSetup]
		public void Setup()
		{
			var trigger = new MultiTrigger(typeof(MockElement))
			{
				Conditions =
				{
					new PropertyCondition { Property = ConditionProperty, Value = "foobar" },
					new PropertyCondition { Property = OtherConditionProperty, Value = "foobaz" },
				},
			};

			_element = new MockElement();
			_element.Triggers.Add(trigger);
		}

		[Benchmark]
		public void ToggleChildCondition()
		{
			var element = _element;
			for (int i = 0; i < Iterations; i++)
			{
				element.SetValue(ConditionProperty, "foobar");
				element.SetValue(ConditionProperty, "");
			}
		}

		sealed class MockElement : VisualElement
		{
		}
	}
}
