namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 20039, "Threshold for SwipeGestureRecognizer doesn't work", PlatformAffected.iOS)]
public class Issue20039 : ContentPage
{
	readonly Dictionary<string, int> _counts = new() { ["threshold"] = 0, ["tap"] = 0, ["default"] = 0, ["horizontal"] = 0, ["rotated"] = 0, ["scroll"] = 0, ["pan"] = 0, ["panswipe"] = 0, ["direction"] = 0 };
	readonly Label _result = new() { AutomationId = "Result", HeightRequest = 40 };

	public Issue20039()
	{
		var threshold = CreateBox("ThresholdBox", 240, Colors.LightBlue);
		threshold.GestureRecognizers.Add(CreateSwipe("threshold", SwipeDirection.Down, 200));
		var tap = new TapGestureRecognizer();
		tap.Tapped += (_, _) => Increment("tap");
		threshold.GestureRecognizers.Add(tap);

		var defaultBox = CreateBox("DefaultBox", 80, Colors.LightGreen);
		var defaultSwipe = CreateSwipe("default", SwipeDirection.Down, null);
		defaultBox.GestureRecognizers.Add(defaultSwipe);

		var horizontal = CreateBox("HorizontalBox", 50, Colors.LightPink);
		horizontal.GestureRecognizers.Add(CreateSwipe("horizontal", SwipeDirection.Left | SwipeDirection.Right, 200));

		var rotated = CreateBox("RotatedBox", 140, Colors.Khaki);
		rotated.WidthRequest = 140;
		rotated.Rotation = 90;
		rotated.GestureRecognizers.Add(CreateSwipe("rotated", SwipeDirection.Down, 90));

		var scrollParent = new Grid
		{
			HeightRequest = 60,
			Children = { new ScrollView { Content = new Label { Text = "Scrollable child", AutomationId = "ScrollChild", HeightRequest = 400, BackgroundColor = Colors.Lavender } } }
		};
		scrollParent.GestureRecognizers.Add(CreateSwipe("scroll", SwipeDirection.Left, 150));

		var panBox = CreateBox("PanBox", 70, Colors.LightSalmon);
		var pan = new PanGestureRecognizer();
		pan.PanUpdated += (_, e) =>
		{
			if (e.StatusType == GestureStatus.Completed)
				Increment("pan");
		};
		panBox.GestureRecognizers.Add(pan);
		panBox.GestureRecognizers.Add(CreateSwipe("panswipe", SwipeDirection.Down, 60));

		var directionBox = CreateBox("DirectionBox", 50, Colors.LightGray);
		var directionSwipe = CreateSwipe("direction", SwipeDirection.Down, 150);
		directionBox.GestureRecognizers.Add(directionSwipe);

		var button = new Button { Text = "Set Threshold", AutomationId = "SetThreshold" };
		button.Clicked += (_, _) => defaultSwipe.Threshold = 200;

		var directionButton = new Button { Text = "Set Direction", AutomationId = "SetDirection" };
		directionButton.Clicked += (_, _) => directionSwipe.Direction = SwipeDirection.Left;

		Content = new VerticalStackLayout
		{
			Spacing = 2,
			Children = { _result, threshold, defaultBox, horizontal, rotated, scrollParent, panBox, directionBox, new HorizontalStackLayout { button, directionButton } }
		};

		UpdateResult();
	}

	static Label CreateBox(string id, double height, Color color) =>
		new() { Text = id, AutomationId = id, HeightRequest = height, BackgroundColor = color };

	SwipeGestureRecognizer CreateSwipe(string key, SwipeDirection direction, uint? threshold)
	{
		var swipe = new SwipeGestureRecognizer { Direction = direction };
		if (threshold is uint value)
			swipe.Threshold = value;
		swipe.Swiped += (_, _) => Increment(key);
		return swipe;
	}

	void Increment(string key)
	{
		_counts[key]++;
		UpdateResult();
	}

	void UpdateResult() => _result.Text = string.Join(" ", _counts.Select(pair => $"{pair.Key}:{pair.Value}"));
}
