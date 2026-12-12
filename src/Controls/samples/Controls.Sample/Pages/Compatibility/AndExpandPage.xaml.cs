using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace Maui.Controls.Sample.Pages
{
	public partial class AndExpandPage
	{
		int _counter = 0;

		public AndExpandPage()
		{
			InitializeComponent();

			Toggle.Clicked += (sender, args) =>
			{

				switch (_counter % 5)
				{
					case 1:
						ExpandLabel.VerticalOptions = LayoutOptions.Center;
						ExpandLabel.Text = "Expanded row with Center alignment";
						break;
					case 2:
						ExpandLabel.VerticalOptions = LayoutOptions.Start;
						ExpandLabel.Text = "Expanded row with Start alignment";
						break;
					case 3:
						ExpandLabel.VerticalOptions = LayoutOptions.End;
						ExpandLabel.Text = "Expanded row with End alignment";
						break;
					case 4:
						ExpandLabel.VerticalOptions = LayoutOptions.Fill;
						ExpandLabel.Text = "Expanded row with Fill alignment";
						break;
					default:
						ExpandLabel.VerticalOptions = LayoutOptions.Center;
						ExpandLabel.Text = "Not Expanded";
						break;
				}
				LayoutGrid.RowDefinitions[2].Height = _counter % 5 == 0 ? GridLength.Auto : GridLength.Star;
				_counter += 1;
			};
		}
	}
}