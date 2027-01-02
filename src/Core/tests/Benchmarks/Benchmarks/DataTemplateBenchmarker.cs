using System;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// Measures creating <see cref="DataTemplate"/> and <see cref="DataTemplateSelector"/> instances, as XAML
	/// does each time a page or view with templates is inflated, and realizing template content.
	/// </summary>
	[MemoryDiagnoser]
	public class DataTemplateBenchmarker
	{
		static readonly Func<object> LoadTemplate = () => new Label();

		readonly DataTemplate _template = new DataTemplate(LoadTemplate);
		readonly Label _content = new Label();
		DataTemplate _reusingTemplate;

		[GlobalSetup]
		public void Setup() => _reusingTemplate = new DataTemplate(() => _content);

		[Benchmark]
		public DataTemplate CreateFactoryTemplate() => new DataTemplate(LoadTemplate);

		[Benchmark]
		public DataTemplate CreateTypedTemplate() => new DataTemplate(typeof(Label));

		[Benchmark]
		public DataTemplateSelector CreateSelector() => new Selector(_template);

		[Benchmark]
		public object CreateContent() => _reusingTemplate.CreateContent();

		sealed class Selector : DataTemplateSelector
		{
			readonly DataTemplate _template;

			public Selector(DataTemplate template) => _template = template;

			protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => _template;
		}
	}
}
