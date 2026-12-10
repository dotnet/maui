using Microsoft.Maui.Controls.PlatformConfiguration;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;

namespace Maui.Controls.Sample.Issues
{

	[Issue(IssueTracker.Github, 2653, "[UWP] Grid insert z-order on UWP broken in Forms 3",
		PlatformAffected.UWP)]
	public class Issue2653 : TestContentPage
	{
		BoxView bv = null;
		Grid layout = null;
		Label labelInstructions = null;
		Button insertButton = null;
		const string ButtonText = "Insert Box View";
		const string MoveUp = "Move Box View Up";
		const string MoveDown = "Move Box View Down";
		const string BoxViewIsOverlappingButton = "Box View Is Overlapping";
		const string BoxViewTapped = "Box View Tapped";
		const string Success = "BoxView Not Overlapping";
		string instructions = $"Click {ButtonText}. If Box View shows up over me test has failed.";
		const string TestForButtonClicked = "Test For Clicked";
		const string FailureText = "If this is visible test fails";
		const string ClickShouldAddText = "Clicking me should add a top layer of text";

		protected override void Init()
		{
			layout = new Grid { BackgroundColor = Colors.Red, HeightRequest = 120 };

			layout.ColumnDefinitions.Add(new ColumnDefinition() { Width = GridLength.Star });
			layout.RowDefinitions.Add(new RowDefinition() { Height = GridLength.Star });
			layout.Children.Add(new Grid()
			{
				Children =
				{
					new Label()
					{
						Margin = 10,
						Text = FailureText,
						BackgroundColor = Colors.White
					}
				}
			});

			labelInstructions = new Label { Text = instructions, AutomationId = "OverlapResult" };

			insertButton = new Button()
			{
				AutomationId = ButtonText,
				Text = ButtonText,
				BackgroundColor = Colors.Green,
				Margin = 10,
				TextColor = Colors.White,
				Command = new Command(() =>
				{
					if (!AddBoxView())
					{
						layout.Children.Remove(bv);
					}
					UpdateOverlapResult();
				})
			};
			layout.Children.Add(insertButton);

			this.On<iOS>().SetUseSafeArea(true);

			Content = new StackLayout()
			{
				Children =
				{
					labelInstructions,
					new Button(){ Text = MoveUp, AutomationId = MoveUp, Command = new Command(() =>
					{
						AddBoxView();
						layout.Children.Remove(bv);
						layout.Children.Add(bv);
					}),  HeightRequest = 45},
					new Button(){ Text = MoveDown, AutomationId = MoveDown, Command = new Command(() =>
					{
						AddBoxView();
						layout.Children.Remove(bv);
						layout.Children.Insert(0, bv);
					}),  HeightRequest = 45},
					layout,
					new Button()
					{
						AutomationId = TestForButtonClicked,
						Text = TestForButtonClicked,
						Command = new Command(UpdateOverlapResult),
						HeightRequest = 45
					},
					new Button()
					{
						Text = ClickShouldAddText, Command = new Command(() =>
						{
							layout.Children.Insert(0, new Label());
							layout.Children.Add(new Grid()
							{
								Children =
								{
									new Label()
									{
										Margin = 10,
										Text = "If you can't see me test has failed",
										BackgroundColor = Colors.White
									}
								}
							});
						}),
						HeightRequest = 45
					}
				}
			};
		}

		bool AddBoxView()
		{
			if (bv != null && layout.Children.Contains(bv))
				return false;

			bv = new BoxView
			{
				AutomationId = "InsertedBox",
				Color = Colors.Purple,
				HorizontalOptions = LayoutOptions.Fill,
				VerticalOptions = LayoutOptions.Fill
			};
			bv.GestureRecognizers.Add(new TapGestureRecognizer
			{
				Command = new Command(() => labelInstructions.Text = BoxViewTapped)
			});
			bv.SizeChanged += (_, _) =>
			{
				if (labelInstructions.Text == instructions)
					UpdateOverlapResult();
			};
			labelInstructions.Text = instructions;

			layout.Children.Insert(0, bv);
			return true;
		}

		void UpdateOverlapResult()
		{
			if (bv == null)
				labelInstructions.Text = String.Empty;
			else if (!layout.Children.Contains(bv))
				labelInstructions.Text = Success;
			else if (bv.Bounds.Contains(insertButton.Bounds.Center))
				labelInstructions.Text = BoxViewIsOverlappingButton;
		}
	}
}
