using System;
using System.ComponentModel;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Gh12305 : ContentPage
{
	public Gh12305() => InitializeComponent();

	public class VM : INotifyPropertyChanged
	{
		int _int1, _int2 = 2;
		bool _flag;

		public int Int1 { get => _int1; set { _int1 = value; PropertyChanged?.Invoke(this, new(nameof(Int1))); } }
		public int Int2 { get => _int2; set { _int2 = value; PropertyChanged?.Invoke(this, new(nameof(Int2))); } }
		public bool Flag { get => _flag; set { _flag = value; PropertyChanged?.Invoke(this, new(nameof(Flag))); } }

		public event PropertyChangedEventHandler PropertyChanged;
	}

	[Collection("Issue")]
	public class Tests : IDisposable
	{
		public Tests() => DispatcherProvider.SetCurrent(new DispatcherProviderStub());

		public void Dispose() => DispatcherProvider.SetCurrent(null);

		[Theory]
		[XamlInflatorData]
		internal void DataTriggerValueBinding(XamlInflator inflator)
		{
			var page = new Gh12305(inflator);
			var vm = new VM();
			page.BindingContext = vm;
			Assert.NotEqual(Colors.Red, page.label.BackgroundColor);

			vm.Int1 = 2;
			Assert.Equal(Colors.Red, page.label.BackgroundColor);

			vm.Int2 = 3;
			Assert.NotEqual(Colors.Red, page.label.BackgroundColor);

			vm.Int1 = 3;
			Assert.Equal(Colors.Red, page.label.BackgroundColor);
		}

		[Theory]
		[XamlInflatorData]
		internal void MultiTriggerBindingConditionValueBinding(XamlInflator inflator)
		{
			var page = new Gh12305(inflator);
			var vm = new VM { Int1 = 2, Flag = true };
			page.BindingContext = vm;
			Assert.Equal(Colors.Red, page.multiLabel.BackgroundColor);

			vm.Int2 = 3;
			Assert.NotEqual(Colors.Red, page.multiLabel.BackgroundColor);

			vm.Int1 = 3;
			Assert.Equal(Colors.Red, page.multiLabel.BackgroundColor);

			vm.Flag = false;
			Assert.NotEqual(Colors.Red, page.multiLabel.BackgroundColor);
		}

		[Fact]
		public void SharedStyleTriggerEvaluatesValueBindingPerTarget()
		{
			var trigger = new DataTrigger(typeof(Label)) { Binding = new Binding("Int1"), Value = new Binding("Int2") };
			trigger.Setters.Add(new Setter { Property = Label.BackgroundColorProperty, Value = Colors.Red });
			var style = new Style(typeof(Label)) { Triggers = { trigger } };
			var a = new Label { Style = style, BindingContext = new VM { Int1 = 2 } };
			var b = new Label { Style = style, BindingContext = new VM { Int1 = 5 } };
			Assert.Equal(Colors.Red, a.BackgroundColor);
			Assert.NotEqual(Colors.Red, b.BackgroundColor);

			((VM)b.BindingContext).Int2 = 5;
			Assert.Equal(Colors.Red, b.BackgroundColor);
			Assert.Equal(Colors.Red, a.BackgroundColor);

			b.Style = null;
			Assert.NotEqual(Colors.Red, b.BackgroundColor);
			Assert.Equal(Colors.Red, a.BackgroundColor);
		}
	}
}
