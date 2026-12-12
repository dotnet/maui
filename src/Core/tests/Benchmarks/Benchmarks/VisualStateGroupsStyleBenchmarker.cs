using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// Applies an implicit-style-like <see cref="Style"/> that declares visual state groups, which clones
	/// the groups for every styled element.
	/// </summary>
	[MemoryDiagnoser]
	public class VisualStateGroupsStyleBenchmarker
	{
		const int Iterations = 100;

		Style _style;

		[Params(1, 3)]
		public int GroupCount { get; set; }

		[GlobalSetup]
		public void Setup()
		{
			var groups = new VisualStateGroupList();
			for (var g = 0; g < GroupCount; g++)
			{
				groups.Add(new VisualStateGroup
				{
					Name = "Group" + g,
					States =
					{
						new VisualState { Name = g == 0 ? VisualStateManager.CommonStates.Normal : "Normal" + g },
						new VisualState
						{
							Name = g == 0 ? VisualStateManager.CommonStates.Disabled : "Disabled" + g,
							Setters = { new Setter { Property = VisualElement.OpacityProperty, Value = 0.5 } }
						},
					}
				});
			}

			_style = new Style(typeof(Button))
			{
				Setters = { new Setter { Property = VisualStateManager.VisualStateGroupsProperty, Value = groups } }
			};
		}

		[Benchmark]
		public void ApplyStyleWithVisualStateGroups()
		{
			for (var i = 0; i < Iterations; i++)
			{
				_ = new Button { Style = _style };
			}
		}
	}
}
