using System;
using Microsoft.Maui.Controls.Core.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

partial class AutomationProperties : ContentPage
{
	public AutomationProperties() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : IDisposable
	{
		public Tests() => Application.Current = new MockApplication();
		public void Dispose() => Application.Current = null;

		[Theory]
		[XamlInflatorData]
		internal void SemanticPropertiesDescription(XamlInflator inflator)
		{
			var layout = new AutomationProperties(inflator);

			Assert.Equal("Name", SemanticProperties.GetDescription(layout.entry));
		}

		[Theory]
		[XamlInflatorData]
		internal void SemanticPropertiesHint(XamlInflator inflator)
		{
			var layout = new AutomationProperties(inflator);

			Assert.Equal("Sets your name", SemanticProperties.GetHint(layout.entry));
		}

		[Theory]
		[XamlInflatorData]
		internal void AutomationPropertiesIsInAccessibleTree(XamlInflator inflator)
		{
			var layout = new AutomationProperties(inflator);
			Application.Current.LoadPage(layout);

			Assert.Equal(true, (bool?)layout.entry.GetValue(Microsoft.Maui.Controls.AutomationProperties.IsInAccessibleTreeProperty));
		}

		[Theory]
		[XamlInflatorData]
		internal void SemanticPropertiesDescriptionBinding(XamlInflator inflator)
		{
			var layout = new AutomationProperties(inflator);
			Application.Current.LoadPage(layout);

			Assert.Equal(layout.label.Text, SemanticProperties.GetDescription(layout.entryDescribedByLabel));
		}
	}
}
