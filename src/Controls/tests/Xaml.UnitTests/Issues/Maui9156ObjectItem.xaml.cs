using System;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public class Maui9156ObjectItemViewModel
{
	public object Item { get; set; } = new Label();
}

public partial class Maui9156ObjectItem : ContentPage
{
	public Maui9156ObjectItem() => InitializeComponent();

	[Collection("Issue")]
	public class Tests : IDisposable
	{
		public Tests() => DispatcherProvider.SetCurrent(new DispatcherProviderStub());
		public void Dispose() => DispatcherProvider.SetCurrent(null);

		[Theory]
		[XamlInflatorData]
		internal void BindingToPrefixedAttachedPropertyAfterObjectSegment(XamlInflator inflator)
		{
			var page = new Maui9156ObjectItem(inflator);
			var item = new Label();
			Maui9156Layout.SetTag(item, "initial");
			page.BindingContext = new Maui9156ObjectItemViewModel { Item = item };

			Assert.Equal("initial", page.tagLabel.Text);
			Maui9156Layout.SetTag(item, "changed");
			Assert.Equal("changed", page.tagLabel.Text);

			var binding = page.tagLabel.GetContext(Label.TextProperty).Bindings.GetValue();
			if (inflator is XamlInflator.SourceGen)
				Assert.IsType<OneWayBindingSlim<Maui9156ObjectItemViewModel, string>>(binding);
		}
	}
}
