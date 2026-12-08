namespace Maui.Controls.Sample;

public partial class TitleBarControlPage : ContentPage
{
	private TitleBarViewModel _viewModel;
	private Microsoft.Maui.Controls.TitleBar _titleBar;

	public TitleBarControlPage()
	{
		InitializeComponent();

		_viewModel = new TitleBarViewModel();
		BindingContext = _viewModel;

		Loaded += MainPage_Loaded;
	}

	private void MainPage_Loaded(object sender, EventArgs e)
	{
		// Setup TitleBar once the page is loaded and the Window is available
		SetupTitleBar();
	}

	private void SetupTitleBar()
	{
		var window = GetParentWindow();
		if (window == null)
			return;

		try
		{
			if (_titleBar is null)
			{
				_titleBar = new Microsoft.Maui.Controls.TitleBar
				{
					HeightRequest = 60
				};

				// Set up visual states for the TitleBar
				VisualStateManager.SetVisualStateGroups(_titleBar, new VisualStateGroupList
				{
					new VisualStateGroup
					{
						Name = "TitleActiveStates",
						States =
						{
							new VisualState
							{
								Name = "TitleBarTitleActive",
								Setters = { new Setter { Property = Microsoft.Maui.Controls.TitleBar.ForegroundColorProperty, Value = Colors.White } }
							},
							new VisualState
							{
								Name = "TitleBarTitleInactive",
								Setters = { new Setter { Property = Microsoft.Maui.Controls.TitleBar.ForegroundColorProperty, Value = Colors.Black } }
							}
						}
					}
				});
			}

			_titleBar.Title = _viewModel.Title;
			_titleBar.Subtitle = _viewModel.Subtitle;
			_titleBar.BackgroundColor = _viewModel.Color;
			_titleBar.ForegroundColor = _viewModel.ForegroundColor;
			_titleBar.Icon = _viewModel.Icon;
			_titleBar.IsVisible = _viewModel.IsVisible;
			_titleBar.TrailingContent = _viewModel.TrailingContent;
			_titleBar.LeadingContent = _viewModel.LeadingContent;
			_titleBar.Content = _viewModel.TitleBarContent;
			_titleBar.FlowDirection = _viewModel.FlowDirection;

			if (!ReferenceEquals(window.TitleBar, _titleBar))
				window.TitleBar = _titleBar;
		}
		catch (Exception ex)
		{
			System.Diagnostics.Debug.WriteLine($"Error setting up TitleBar: {ex.Message}");
		}
	}

	private void OnFlowDirectionCheckBoxChanged(object sender, CheckedChangedEventArgs e)
	{
		if (e.Value)
		{
			_viewModel.FlowDirection = FlowDirection.RightToLeft;
		}
		else
		{
			_viewModel.FlowDirection = FlowDirection.LeftToRight;
		}
	}

	private void OnResetButtonClicked(object sender, EventArgs e)
	{
		BindingContext = null;
		_viewModel.ResetToDefaults();
		BindingContext = _viewModel;

		FlowDirectionRTLCheckBox.IsChecked = false;

		SetupTitleBar();
	}

	private void OnTitleBarContentChanged(object sender, CheckedChangedEventArgs e)
	{
		if (sender is RadioButton radioButton && e.Value)
		{
			switch (radioButton.Value?.ToString())
			{
				case "SearchBar":
					_viewModel.SetSearchBarContent();
					break;

				case "HorizontalStackLayout":
					_viewModel.SetHorizontalStackLayoutContent();
					break;

				case "ProgressBar":
					_viewModel.SetGridWithProgressBar();
					break;
			}
		}
	}

	private void OnApplyButtonClicked(object sender, EventArgs e)
	{
		SetupTitleBar();
	}
}
