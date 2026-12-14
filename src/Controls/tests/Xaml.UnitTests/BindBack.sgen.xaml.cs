#nullable enable
using System;
using System.ComponentModel;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public class BindBackViewModel : INotifyPropertyChanged
{
	string _name = "John";

	public string Name => _name;

	public string GetName() => _name;

	public void SetName(string value)
	{
		_name = value;
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
	}

	public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class BindBack : ContentPage
{
	public BindBack() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : IDisposable
	{
		public Tests() => DispatcherProvider.SetCurrent(new DispatcherProviderStub());

		public void Dispose() => DispatcherProvider.SetCurrent(null);

		[Fact]
		public void TargetChangesAreWrittenBackThroughTheBindBackMethod()
		{
			var vm = new BindBackViewModel();
			var oneWayToSourceVm = new BindBackViewModel();
			var page = new BindBack(XamlInflator.SourceGen);
			page.oneWayToSourceBindingEntry.BindingContext = oneWayToSourceVm;
			page.BindingContext = vm;
			Assert.Equal("John", page.methodExpressionEntry.Text);
			Assert.Equal("John", page.propertyExpressionEntry.Text);
			Assert.Equal("John", page.bindingEntry.Text);

			page.methodExpressionEntry.Text = "Jane";
			Assert.Equal("Jane", vm.Name);
			Assert.Equal("Jane", page.propertyExpressionEntry.Text);
			Assert.Equal("Jane", page.bindingEntry.Text);

			page.propertyExpressionEntry.Text = "Joe";
			Assert.Equal("Joe", vm.Name);
			Assert.Equal("Joe", page.methodExpressionEntry.Text);

			page.bindingEntry.Text = "Jim";
			Assert.Equal("Jim", vm.Name);
			Assert.Equal("Jim", page.methodExpressionEntry.Text);

			Assert.Equal("Jim", page.methodBindingEntry.Text);
			page.methodBindingEntry.Text = "Jack";
			Assert.Equal("Jack", vm.Name);
			Assert.Equal("Jack", page.bindingEntry.Text);

			page.oneWayToSourceBindingEntry.Text = "Jill";
			Assert.Equal("Jill", oneWayToSourceVm.Name);
			Assert.Equal("Jack", vm.Name);
		}

		[Fact]
		public void BindingWithBindBackThrowsWhenNotCompiled()
		{
			IMarkupExtension<BindingBase> extension = new BindingExtension { Path = "Name", BindBack = "SetName" };

			Assert.Throws<InvalidOperationException>(() => extension.ProvideValue(null!));
		}
	}
}
