using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class PathSeparationArcTests
{
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void StandaloneArcsCanBeSeparated(bool previousFigure, bool closed)
	{
		var path = new PathF();
		if (previousFigure)
		{
			path.MoveTo(0, 0).LineTo(10, 10);
			path.Close();
		}
		var arc = new PathF().AddArc(20, 30, 60, 70, 10, 120, true);
		path.AddArc(20, 30, 60, 70, 10, 120, true);
		if (closed)
		{
			path.Close();
			arc.Close();
		}
		var parts = path.Separate();
		Assert.Equal(previousFigure ? 2 : 1, parts.Count);
		Assert.Equal(arc, parts[parts.Count - 1]);
		Assert.Equal(closed, parts[parts.Count - 1].Closed);
		Assert.Equal(1, parts[parts.Count - 1].SubPathCount);
	}
}
