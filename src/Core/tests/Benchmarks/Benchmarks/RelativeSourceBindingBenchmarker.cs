using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// Measures RelativeSource bindings ({RelativeSource AncestorType=...} and {TemplateBinding ...}) while a visual tree
	/// is built. XAML and DataTemplates build trees bottom-up: bindings are applied before their element has a parent.
	/// </summary>
	[MemoryDiagnoser]
	public class RelativeSourceBindingBenchmarker
	{
		const int LabelsPerTree = 10;

		[Params(4, 12)]
		public int Depth { get; set; }

		public sealed class TitleView : TemplatedView
		{
			public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(TitleView), "Title");

			public string Title
			{
				get => (string)GetValue(TitleProperty);
				set => SetValue(TitleProperty, value);
			}
		}

		static Label CreateAncestorLabel(bool typed)
		{
			var label = new Label();
			if (typed)
			{
				label.SetBinding(Label.TextProperty, new TypedBinding<ContentPage, string>(static p => (p.Title, true), null, null)
				{
					Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(ContentPage)),
				});
			}
			else
			{
				label.SetBinding(Label.TextProperty, new Binding(nameof(ContentPage.Title), source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(ContentPage))));
			}
			return label;
		}

		static Label CreateTemplatedLabel(bool typed)
		{
			var label = new Label();
			if (typed)
			{
				label.SetBinding(Label.TextProperty, new TypedBinding<TitleView, string>(static v => (v.Title, true), null, null)
				{
					Source = RelativeBindingSource.TemplatedParent,
				});
			}
			else
			{
				label.SetBinding(Label.TextProperty, new Binding(nameof(TitleView.Title), source: RelativeBindingSource.TemplatedParent));
			}
			return label;
		}

		View BuildBottomUp(System.Func<Label> createLabel)
		{
			var layout = new VerticalStackLayout();
			for (int i = 0; i < LabelsPerTree; i++)
				layout.Add(createLabel());

			View current = layout;
			for (int i = 1; i < Depth; i++)
			{
				var parent = new Grid();
				parent.Add(current);
				current = parent;
			}
			return current;
		}

		[Benchmark(Baseline = true)]
		public ContentPage AncestorType_BottomUp() => new ContentPage { Title = "Page", Content = BuildBottomUp(static () => CreateAncestorLabel(typed: false)) };

		[Benchmark]
		public ContentPage AncestorType_BottomUp_Typed() => new ContentPage { Title = "Page", Content = BuildBottomUp(static () => CreateAncestorLabel(typed: true)) };

		[Benchmark]
		public ContentPage AncestorType_TopDown()
		{
			var page = new ContentPage { Title = "Page" };
			var current = new Grid();
			page.Content = current;
			for (int i = 1; i < Depth; i++)
			{
				var child = new Grid();
				current.Add(child);
				current = child;
			}
			for (int i = 0; i < LabelsPerTree; i++)
				current.Add(CreateAncestorLabel(typed: false));
			return page;
		}

		[Benchmark]
		public TitleView TemplateBinding_ApplyTemplate() => CreateTemplatedView(typed: false);

		[Benchmark]
		public TitleView TemplateBinding_ApplyTemplate_Typed() => CreateTemplatedView(typed: true);

		TitleView CreateTemplatedView(bool typed)
		{
			var view = new TitleView();
			view.ControlTemplate = new ControlTemplate(() => BuildBottomUp(() => CreateTemplatedLabel(typed)));
			return view;
		}
	}
}
