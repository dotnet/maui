using System.Collections;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using IShape = Microsoft.Maui.Graphics.IShape;

namespace Benchmarks.Droid;

sealed class RebindItem(bool alternate)
{
	public string Title => alternate ? "Second item with more text" : "First item";
	public string Glyph => alternate ? "B" : "A";
	public bool On => alternate;
	public bool Off => !alternate;
	public double Progress => alternate ? 0.75 : 0.25;
	public double Step => alternate ? 7 : 3;
	public float Rotation => alternate ? 6 : 0;
	public int Choice => alternate ? 2 : 1;
	public DateTime? Date => alternate ? new(2026, 9, 18) : new(2026, 5, 6);
	public TimeSpan? Time => alternate ? new(16, 5, 0) : new(8, 30, 0);
	public Color Accent => alternate ? Colors.DarkOrange : Colors.SteelBlue;
	public string FileImage => alternate ? "rebind_tile.png" : "dotnet_bot.png";
	public Brush Solid { get; } = new SolidColorBrush(alternate ? Colors.DarkOrange : Colors.SteelBlue);
	public Brush Gradient { get; } = new LinearGradientBrush(new GradientStopCollection
	{
		new(alternate ? Colors.Orange : Colors.LightBlue, 0),
		new(alternate ? Colors.DarkRed : Colors.DarkBlue, 1)
	}, new Point(0, 0), new Point(1, 1));
	public IShape BorderShape { get; } = new RoundRectangle { CornerRadius = alternate ? 10 : 4 };
	public Geometry Geometry { get; } = new PathGeometryConverter().ConvertFromInvariantString(
		alternate ? "M 0,0 L 28,10 L 5,24 Z" : "M 0,0 L 18,9 L 0,22 Z") as Geometry
		?? throw new InvalidOperationException("Invalid benchmark geometry.");
	public PointCollection Points { get; } = [new(0, 0), new(alternate ? 28 : 20, 5), new(12, 22), new(3, 16)];
	public IList Choices { get; } = alternate ? new[] { "East", "West", "North" } : new[] { "Red", "Green", "Blue" };
	public string[] CarouselItems { get; } = alternate ? ["East", "West", "North"] : ["Red", "Green", "Blue"];
	public IDrawable Drawing { get; } = new TileDrawable(alternate ? Colors.DarkOrange : Colors.SteelBlue);

	sealed class TileDrawable(Color color) : IDrawable
	{
		public void Draw(ICanvas canvas, RectF dirtyRect)
		{
			canvas.FillColor = color;
			canvas.FillRectangle(dirtyRect);
		}
	}
}
