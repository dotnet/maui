using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	[MemoryDiagnoser]
	public class ElementEffectsBenchmarker
	{
		const int Iterations = 10_000;

		readonly MockElement _element = new();
		readonly MockElement _elementWithEffectProvider = new();

		[GlobalSetup]
		public void Setup()
		{
			_element.Effects.Add(new MockEffect());

			_elementWithEffectProvider.Effects.Add(new MockEffect());
			_elementWithEffectProvider.Effects.Add(new MockEffect());
		}

		/// <summary>
		/// Every property change on an element with effects notifies each effect.
		/// </summary>
		[Benchmark]
		public void SetPropertyWithEffect()
		{
			for (int i = 0; i < Iterations; i++)
			{
				_element.Text = "a";
				_element.Text = "b";
			}
		}

		/// <summary>
		/// Swapping the effect control provider detaches and reattaches every effect.
		/// </summary>
		[Benchmark]
		public void SwapEffectControlProvider()
		{
			var controller = (IElementController)_elementWithEffectProvider;
			for (int i = 0; i < Iterations; i++)
			{
				controller.EffectControlProvider = MockEffectControlProvider.Instance;
				controller.EffectControlProvider = null;
			}
		}

		class MockElement : Element
		{
			public static readonly BindableProperty TextProperty = BindableProperty.Create(
				nameof(Text),
				typeof(string),
				typeof(MockElement));

			public string Text
			{
				get => (string)GetValue(TextProperty);
				set => SetValue(TextProperty, value);
			}
		}

		class MockEffect : Effect
		{
			protected override void OnAttached()
			{
			}

			protected override void OnDetached()
			{
			}
		}

		class MockEffectControlProvider : IEffectControlProvider
		{
			public static readonly MockEffectControlProvider Instance = new();

			public void RegisterEffect(Effect effect)
			{
			}
		}
	}
}
