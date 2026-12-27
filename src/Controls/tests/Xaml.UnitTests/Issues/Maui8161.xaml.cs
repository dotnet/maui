using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public class Maui8161ViewModel
{
	// Also has a Name property: before inference, item templates were silently compiled against this type.
	public string Name { get; set; } = "Page";

	public ObservableCollection<Maui8161Item> Items { get; } = new()
	{
		new Maui8161Item { Name = "A" },
		new Maui8161Item { Name = "B" },
	};

	public Maui8161Item Selected { get; private set; }

	public Command<Maui8161Item> SelectCommand => new(item => Selected = item);

	public List<Maui8161Group> Groups { get; } = new()
	{
		new Maui8161Group("Group 1") { new Maui8161Item { Name = "C" } },
	};
}

public class Maui8161Item
{
	public string Name { get; set; } = "";
}

public class Maui8161Group : List<Maui8161Item>
{
	public Maui8161Group(string title) => Title = title;

	public string Title { get; }
}

/// <summary>
/// https://github.com/dotnet/maui/issues/8161: infer a DataTemplate's x:DataType from ItemsSource.
/// </summary>
public partial class Maui8161 : ContentPage
{
	public Maui8161() => InitializeComponent();

	[Collection("Issue")]
	public class Tests
	{
		[Theory]
		[XamlInflatorData]
		internal void ItemTemplateBindsToItem(XamlInflator inflator)
		{
			var page = new Maui8161(inflator) { BindingContext = new Maui8161ViewModel() };
			var item = new Maui8161Item { Name = "Item" };

			var label = CreateLabel(page.Flat.ItemTemplate, item);

			Assert.Equal("Item", label.Text);
			AssertBindingType<Maui8161Item>(label, inflator);
		}

		[Theory]
		[XamlInflatorData]
		internal void GroupedTemplatesBindToGroupAndItem(XamlInflator inflator)
		{
			var page = new Maui8161(inflator) { BindingContext = new Maui8161ViewModel() };
			var group = new Maui8161Group("Header") { new Maui8161Item { Name = "Child" } };

			var header = CreateLabel(page.Grouped.GroupHeaderTemplate, group);
			var item = CreateLabel(page.Grouped.ItemTemplate, group[0]);

			Assert.Equal("Header", header.Text);
			Assert.Equal("Child", item.Text);
			AssertBindingType<Maui8161Group>(header, inflator);
			AssertBindingType<Maui8161Item>(item, inflator);
		}

		[Theory]
		[XamlInflatorData]
		internal void BindableLayoutTemplateBindsToItem(XamlInflator inflator)
		{
			var page = new Maui8161(inflator) { BindingContext = new Maui8161ViewModel() };

			var labels = page.Bindable.Children.OfType<Label>().Select(l => l.Text).ToArray();

			Assert.Equal(new[] { "A", "B" }, labels);
			AssertBindingType<Maui8161Item>((Label)page.Bindable.Children[0], inflator);
		}

		[Theory]
		[XamlInflatorData]
		internal void ItemTemplateReachesPageViewModelThroughReference(XamlInflator inflator)
		{
			var viewModel = new Maui8161ViewModel();
			var page = new Maui8161(inflator) { BindingContext = viewModel };
			var item = viewModel.Items[1];

			var button = Assert.IsType<Button>(page.Commands.ItemTemplate.CreateContent());
			button.BindingContext = item;
			button.Command.Execute(button.CommandParameter);

			Assert.Same(item, viewModel.Selected);
			if (inflator == XamlInflator.SourceGen)
				Assert.IsType<OneWayBindingSlim<Maui8161, System.Windows.Input.ICommand>>(Assert.IsType<SourcedBindingSlim>(button.GetContext(Button.CommandProperty)!.Bindings.GetValue()).Binding);
		}

		static Label CreateLabel(Microsoft.Maui.Controls.DataTemplate template, object bindingContext)
		{
			var label = Assert.IsType<Label>(template.CreateContent());
			label.BindingContext = bindingContext;
			return label;
		}

		static void AssertBindingType<TSource>(Label label, XamlInflator inflator)
		{
			var binding = label.GetContext(Label.TextProperty)!.Bindings.GetValue();
			// Label.TextProperty is a BindableProperty<string>, so SourceGen creates a slim binding for a plain path.
			if (inflator == XamlInflator.SourceGen)
				Assert.IsType<OneWayBindingSlim<TSource, string>>(binding);
		}
	}
}
