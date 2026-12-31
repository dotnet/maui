using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// Applies style classes to elements, replaces them and moves styled elements between resource scopes.
	/// </summary>
	[MemoryDiagnoser]
	public class StyleClassBenchmarker
	{
		const int Iterations = 100;

		static readonly string[] s_classes = { "accent", "big" };
		static readonly string[] s_sameClasses = { "accent", "big" };

		ContentView _scope;
		ContentView _otherScope;
		Label _label;

		static ResourceDictionary CreateResources() => new ResourceDictionary
		{
			new Style(typeof(Label)) { Class = "accent", Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } } },
			new Style(typeof(Label)) { Class = "big", Setters = { new Setter { Property = Label.FontSizeProperty, Value = 30d } } },
		};

		[GlobalSetup]
		public void Setup()
		{
			var resources = CreateResources();
			_scope = new ContentView { Resources = resources };
			_otherScope = new ContentView { Resources = resources };
			_label = new Label { StyleClass = s_classes };
			_scope.Content = _label;
		}

		[Benchmark]
		public void CreateLabelsWithStyleClass()
		{
			for (var i = 0; i < Iterations; i++)
			{
				var label = new Label();
				_scope.Content = label;
				label.StyleClass = s_classes;
			}
			_scope.Content = _label;
		}

		[Benchmark]
		public void ReplaceStyleClass()
		{
			// A fresh label per operation keeps per-element accumulation from leaking into later operations.
			var label = new Label();
			_scope.Content = label;
			for (var i = 0; i < Iterations; i++)
				label.StyleClass = (i & 1) == 0 ? s_classes : s_sameClasses;
			_scope.Content = _label;
		}

		[Benchmark]
		public void MoveStyledLabelBetweenScopes()
		{
			for (var i = 0; i < Iterations; i++)
			{
				var (from, to) = (i & 1) == 0 ? (_scope, _otherScope) : (_otherScope, _scope);
				from.Content = null;
				to.Content = _label;
			}
		}
	}
}
