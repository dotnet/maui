using System.Windows.Input;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Benchmarks.Droid;

public sealed class CreateTask(int index)
{
	public string Title { get; } = index % 3 == 0 ? $"Task {index} with a longer title that wraps onto a second line" : $"Task {index}";
	public string Subtitle { get; } = $"Due in {index % 7 + 1} days";
	public bool IsCompleted { get; set; } = index % 4 == 0;
}

public sealed class CreateTag(string title, Color color)
{
	public string Title { get; } = title;
	public Brush DisplayColor { get; } = new SolidColorBrush(color);
}

public sealed class CreateProject(int index)
{
	static readonly CreateTag[] AllTags =
	[
		new("work", Colors.SteelBlue), new("home", Colors.SeaGreen), new("urgent", Colors.IndianRed),
		new("later", Colors.DarkOrange), new("ideas", Colors.MediumPurple),
	];

	public string Name { get; } = $"Project {index}";
	public string Description { get; } = $"Description of project {index}, long enough to wrap in a 200-wide card.";
	public string Icon { get; } = index % 2 == 0 ? "\u2605" : "\u25CF";
	public string AccessibilityDescription { get; } = $"Project {index}";
	public CreateTag[] Tags { get; } = [AllTags[index % 5], AllTags[(index + 1) % 5], AllTags[(index + 2) % 5]];
}

public sealed class CreateHostModel
{
	public ICommand TaskCompletedCommand { get; } = new Command<CreateTask>(static _ => { });
}
