namespace MauiApp._1.Models;

public class CategoryChartData
{
	public string Title { get; set; } = string.Empty;
	public int Count { get; set; }
	public Color Color { get; set; } = Colors.Transparent;

	public string Description => $"{Title}, {Count} {(Count == 1 ? "task" : "tasks")}";

	public CategoryChartData(string title, int count, Color color)
	{
		Title = title;
		Count = count;
		Color = color;
	}
}
