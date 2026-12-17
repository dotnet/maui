namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 20039, "Threshold for SwipeGestureRecognizer doesn't work", PlatformAffected.iOS)]
public class Issue20039 : ContentPage
{
	readonly Dictionary<string, int> _counts = new() { ["threshold"] = 0, ["tap"] = 0, ["default"] = 0, ["horizontal"] = 0, ["rotated"] = 0, ["scroll"] = 0 };
	readonly Label _result = new() { AutomationId = "Result", HeightRequest = 40 };

	public Issue20039()
	{
		var threshold = CreateBox("ThresholdBox", 250, Colors.LightBlue);
		threshold.GestureRecognizers.Add(CreateSwipe("threshold", SwipeDirection.Down, 200));
		var tap = new TapGestureRecognizer();
		tap.Tapped += (_, _) => Increment("tap");
		threshold.GestureRecognizers.Add(tap);

		var defaultBox = CreateBox("DefaultBox", 100, Colors.LightGreen);
		var defaultSwipe = CreateSwipe("default", SwipeDirection.Down, null);
		defaultBox.GestureRecognizers.Add(defaultSwipe);

		var horizontal = CreateBox("HorizontalBox", 80, Colors.LightPink);
		horizontal.GestureRecognizers.Add(CreateSwipe("horizontal", SwipeDirection.Left | SwipeDirection.Right, 200));

		var rotated = CreateBox("RotatedBox", 140, Colors.Khaki);
		rotated.WidthRequest = 140;
		rotated.Rotation = 90;
		rotated.GestureRecognizers.Add(CreateSwipe("rotated", SwipeDirection.Down, 90));

		var scrollParent = new Grid
		{
			HeightRequest = 100,
			Children = { new ScrollView { Content = new Label { Text = "Scrollable child", AutomationId = "ScrollChild", HeightRequest = 400, BackgroundColor = Colors.Lavender } } }
		};
		scrollParent.GestureRecognizers.Add(CreateSwipe("scroll", SwipeDirection.Left, 150));

		var button = new Button { Text = "Set Threshold", AutomationId = "SetThreshold" };
		button.Clicked += (_, _) => defaultSwipe.Threshold = 200;

		Content = new VerticalStackLayout
		{
			Spacing = 4,
			Children = { _result, threshold, defaultBox, horizontal, rotated, scrollParent, button }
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
