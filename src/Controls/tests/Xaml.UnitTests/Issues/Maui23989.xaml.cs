using System;
using System.Collections.Generic;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

[Collection("Issue")]
public partial class Maui23989
{
	public Maui23989() => InitializeComponent();

	public class Test : BaseTestFixture
	{
		protected internal override void Setup()
		{
			base.Setup();
			Application.SetCurrentApplication(new MockApplication());
		}

		[Theory]
		[XamlInflatorData]
		internal void ItemDisplayBindingWithoutDataTypeFails(XamlInflator inflator)
		{

			var layout = new Maui23989(inflator);
			//without x:DataType, bindings aren't compiled
			Assert.IsType<Binding>(layout.picker0.ItemDisplayBinding);
			if (inflator == XamlInflator.SourceGen)
				Assert.IsType<OneTimeBindingSlim<MockItemViewModel, string>>(Assert.IsType<BindingSlimAdapter>(layout.picker1.ItemDisplayBinding).Binding);
			else
				Assert.IsType<Binding>(layout.picker1.ItemDisplayBinding);

			layout.BindingContext = new MockViewModel
			{
				Items = [
					new() { Title = "item1" },
					new() { Title = "item2" },
					new() { Title = "item3" },
				]
			};

			Assert.Equal("item1", layout.picker0.Items[0]);
			Assert.Equal("item1", layout.picker1.Items[0]);
		}
	}
}