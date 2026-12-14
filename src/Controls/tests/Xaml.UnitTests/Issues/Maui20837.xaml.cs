using System;
using Microsoft.Maui.Layouts;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui20837 : ContentPage
{
	public Maui20837() => InitializeComponent();

	[Collection("Issue")]
	public class Tests : IDisposable
	{
		const string FlexLayout2Switch = "Microsoft.Maui.RuntimeFeature.IsFlexLayout2Enabled";
		readonly bool _previousFlexLayout2Enabled = RuntimeFeature.IsFlexLayout2Enabled;

		public Tests() => AppContext.SetSwitch(FlexLayout2Switch, true);

		public void Dispose() => AppContext.SetSwitch(FlexLayout2Switch, _previousFlexLayout2Enabled);

		[Theory]
		[XamlInflatorData]
		internal void GapsBindAndFlexLineOptionsInflate(XamlInflator inflator)
		{
			var page = new Maui20837(inflator) { BindingContext = new { Row = 7d, Column = 5d } };

			Assert.Equal(7, page.layout.RowGap);
			Assert.Equal(5, page.layout.ColumnGap);
			Assert.Equal(1, FlexLayout.GetGrow(page.child));
			Assert.True(FlexLayout.GetWrapBefore(page.child));
			Assert.Equal(FlexJustify.Start, page.layout.JustifyLastLine);
			Assert.Equal(2, page.layout.MaxItemsPerLine);

			page.BindingContext = new { Row = 9d, Column = 10d };
			Assert.Equal(9, page.layout.RowGap);
			Assert.Equal(10, page.layout.ColumnGap);
		}
	}
}
