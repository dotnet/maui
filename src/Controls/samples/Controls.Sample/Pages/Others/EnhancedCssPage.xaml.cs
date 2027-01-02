using Microsoft.Maui.Controls;

namespace Maui.Controls.Sample.Pages
{
	public partial class EnhancedCssPage
	{
		public EnhancedCssPage()
		{
			InitializeComponent();
		}

		void OnEnabledToggled(object? sender, ToggledEventArgs e)
		{
			primary.IsEnabled = e.Value;
			danger.IsEnabled = e.Value;
			secondary.IsEnabled = e.Value;
		}
	}
}
