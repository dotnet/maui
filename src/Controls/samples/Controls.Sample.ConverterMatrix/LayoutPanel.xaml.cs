using Microsoft.Maui.Controls.Shapes;

namespace MauiApp1;

public partial class LayoutPanel : ContentView
{
    bool compact;
    public LayoutPanel() => InitializeComponent();
    void ToggleLayout(object? s, EventArgs e) => SetCompact(!compact);
    void SetCompact(bool value)
    {
        compact = value;
        StarRow.Height = value ? new GridLength(35) : GridLength.Star;
        WeightedRow.Height = value ? GridLength.Star : new GridLength(2, GridUnitType.Star);
        StarCol.Width = value ? new GridLength(35) : GridLength.Star;
        WeightedCol.Width = value ? GridLength.Star : new GridLength(2, GridUnitType.Star);
        LayoutState.Text = value ? "Compact • Auto / 35 / * / 48" : "Expanded • Auto / * / 2* / 48";
        Probe.Event("layout", compact ? "compact" : "expanded");
    }
    public async Task Verify(Probe p)
    {
        p.Equal("grid.row.auto", GridLength.Auto, AutoRow.Height);
        p.Equal("grid.row.star", GridLength.Star, StarRow.Height);
        p.Equal("grid.row.weighted", new GridLength(2, GridUnitType.Star), WeightedRow.Height);
        p.Equal("grid.row.fixed", new GridLength(48), FixedRow.Height);
        p.Equal("grid.col.auto", GridLength.Auto, AutoCol.Width);
        p.Equal("grid.col.star", GridLength.Star, StarCol.Width);
        p.Equal("grid.col.weighted", new GridLength(2, GridUnitType.Star), WeightedCol.Width);
        p.Equal("grid.col.fixed", new GridLength(48), FixedCol.Width);
        p.True("layout.native-handler", Board.Handler is not null);
        p.True("layout.auto.measured", AutoCell.Width > 0 && AutoCell.Height > 0);
        p.Near("layout.fixed.width", 48, FixedCell.Width);
        p.Near("layout.fixed.height", 48, FixedCell.Height);
        p.Near("layout.weighted.width", 2, WeightedCell.Width / StarCell.Width);
        p.Near("layout.weighted.height", 2, WeightedCell.Height / StarCell.Height);
        p.Equal("converter.thickness.four", new Thickness(8,12,16,20), Card.Padding);
        p.Equal("converter.thickness.two", new Thickness(2,4), Card.Margin);
        p.Equal("converter.corner-radius", new CornerRadius(4,8,12,16), RoundShape.CornerRadius);
        p.Equal("converter.brush", Colors.AliceBlue, ((SolidColorBrush)Card.Background).Color);
        p.Equal("converter.color", Colors.Teal, StarCell.Color);
        p.True("converter.keyboard", ReferenceEquals(Keyboard.Email, Email.Keyboard));
        p.Equal("converter.image", "dotnet_bot.png", ((FileImageSource)Bot.Source).File);
        p.True("converter.image.native-handler", Bot.Handler is not null);
        p.True("converter.geometry", RouteShape.Data is PathGeometry);
        p.Equal("converter.dash.count", 2, RouteShape.StrokeDashArray.Count);
        p.Near("converter.dash.value", 3, RouteShape.StrokeDashArray[1]);
        p.Equal("converter.points.count", 3, Triangle.Points.Count);
        p.Equal("converter.points.value", new Point(25,0), Triangle.Points[1]);
        p.Equal("setter.onplatform.columns.count", 2, PlatformGrid.ColumnDefinitions.Count);
        p.Equal("setter.onplatform.columns.weight", new GridLength(2, GridUnitType.Star), PlatformGrid.ColumnDefinitions[1].Width);
        p.Equal("setter.onidiom.rows.count", 2, PlatformGrid.RowDefinitions.Count);
        for (int cycle = 0; cycle < 3; cycle++)
        {
            SetCompact(true); await Task.Delay(160);
            p.Near($"layout.c{cycle}.compact.width", 35, StarCell.Width);
            p.Near($"layout.c{cycle}.compact.height", 35, StarCell.Height);
            p.True($"layout.c{cycle}.compact.reflow", WeightedCell.Width > StarCell.Width && WeightedCell.Height > StarCell.Height);
            SetCompact(false); await Task.Delay(160);
            p.Near($"layout.c{cycle}.restored.width", 2, WeightedCell.Width / StarCell.Width);
            p.Near($"layout.c{cycle}.restored.height", 2, WeightedCell.Height / StarCell.Height);
        }
    }
}
