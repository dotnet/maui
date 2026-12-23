using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Path = Microsoft.Maui.Controls.Shapes.Path;

namespace Benchmarks.Droid;

static class RebindTemplates
{
	static readonly string[] MixedCases =
	[
		"Label", "LabelFormatted", "ButtonText", "ImageButton", "ImageFile", "ImageFont",
		"Entry", "Editor", "SearchBar", "CheckBox", "Switch", "RadioButton",
		"Slider", "Stepper", "ProgressBar", "ActivityIndicator", "DatePicker", "TimePicker",
		"Picker", "BoxView", "Border", "Frame", "Rectangle", "Ellipse",
		"Line", "Path", "Polygon", "GraphicsView", "ContentView", "RefreshView",
		"IndicatorView", "SwipeView", "Grid", "HorizontalStackLayout",
	];

	public static IEnumerable<string> Scenarios =>
		MixedCases.Concat(["ButtonImage", "Polyline", "RoundRectangle", "ScrollView", "StackLayout", "VerticalStackLayout", "CarouselView", "Mixed"]);

	public static View Create(string scenario)
	{
		switch (scenario)
		{
			case "Label":
				return TextLabel();
			case "LabelFormatted":
				{
					var title = new Span();
					title.SetBinding(Span.TextProperty, static (RebindItem item) => item.Title);
					title.SetBinding(Span.TextColorProperty, static (RebindItem item) => item.Accent);
					var glyph = new Span { FontAttributes = FontAttributes.Bold };
					glyph.SetBinding(Span.TextProperty, static (RebindItem item) => item.Glyph);
					return new Label { FormattedText = new FormattedString { Spans = { title, glyph } } };
				}
			case "ButtonText":
			case "ButtonImage":
				{
					var button = new Button { Padding = 0, MinimumHeightRequest = 0, MinimumWidthRequest = 0 };
					button.SetBinding(Button.TextProperty, static (RebindItem item) => item.Glyph);
					button.SetBinding(VisualElement.BackgroundProperty, static (RebindItem item) => item.Gradient);
					if (scenario == "ButtonImage")
						button.SetBinding(Button.ImageSourceProperty, static (RebindItem item) => item.FileImage);
					return button;
				}
			case "ImageButton":
				{
					var button = new ImageButton { Padding = 0, MinimumHeightRequest = 0, MinimumWidthRequest = 0, Aspect = Aspect.AspectFit };
					button.SetBinding(ImageButton.SourceProperty, static (RebindItem item) => item.FileImage);
					button.SetBinding(VisualElement.BackgroundColorProperty, static (RebindItem item) => item.Accent);
					return button;
				}
			case "ImageFile":
				{
					var image = new Image();
					image.SetBinding(Image.SourceProperty, static (RebindItem item) => item.FileImage);
					return image;
				}
			case "ImageFont":
				{
					var source = new FontImageSource { Size = 22 };
					source.SetBinding(FontImageSource.GlyphProperty, static (RebindItem item) => item.Glyph);
					source.SetBinding(FontImageSource.ColorProperty, static (RebindItem item) => item.Accent);
					return new Image { Source = source };
				}
			case "Entry":
				return BindInput(new Entry());
			case "Editor":
				return BindInput(new Editor());
			case "SearchBar":
				return BindInput(new SearchBar());
			case "CheckBox":
				{
					var view = new CheckBox();
					view.SetBinding(CheckBox.IsCheckedProperty, static (RebindItem item) => item.On, BindingMode.OneWay);
					view.SetBinding(CheckBox.ColorProperty, static (RebindItem item) => item.Accent);
					return view;
				}
			case "Switch":
				{
					var view = new Switch();
					view.SetBinding(Switch.IsToggledProperty, static (RebindItem item) => item.On, BindingMode.OneWay);
					view.SetBinding(Switch.OnColorProperty, static (RebindItem item) => item.Accent);
					view.SetBinding(Switch.ThumbColorProperty, static (RebindItem item) => item.Accent);
					return view;
				}
			case "RadioButton":
				{
					var first = new RadioButton { GroupName = "Rebind" };
					first.SetBinding(RadioButton.IsCheckedProperty, static (RebindItem item) => item.On, BindingMode.OneWay);
					first.SetBinding(RadioButton.ContentProperty, static (RebindItem item) => item.Glyph);
					var second = new RadioButton { GroupName = "Rebind", Content = "Other" };
					second.SetBinding(RadioButton.IsCheckedProperty, static (RebindItem item) => item.Off, BindingMode.OneWay);
					return new HorizontalStackLayout { Children = { first, second } };
				}
			case "Slider":
				{
					var view = new Slider();
					view.SetBinding(Slider.ValueProperty, static (RebindItem item) => item.Progress, BindingMode.OneWay);
					view.SetBinding(Slider.ThumbColorProperty, static (RebindItem item) => item.Accent);
					return view;
				}
			case "Stepper":
				{
					var view = new Stepper { Maximum = 10 };
					view.SetBinding(Stepper.ValueProperty, static (RebindItem item) => item.Step, BindingMode.OneWay);
					return view;
				}
			case "ProgressBar":
				{
					var view = new ProgressBar();
					view.SetBinding(ProgressBar.ProgressProperty, static (RebindItem item) => item.Progress);
					view.SetBinding(ProgressBar.ProgressColorProperty, static (RebindItem item) => item.Accent);
					return view;
				}
			case "ActivityIndicator":
				{
					var view = new ActivityIndicator();
					view.SetBinding(ActivityIndicator.IsRunningProperty, static (RebindItem item) => item.On, BindingMode.OneWay);
					view.SetBinding(ActivityIndicator.ColorProperty, static (RebindItem item) => item.Accent);
					return view;
				}
			case "DatePicker":
				{
					var view = new DatePicker { Format = "MM/dd" };
					view.SetBinding(DatePicker.DateProperty, static (RebindItem item) => item.Date, BindingMode.OneWay);
					view.SetBinding(DatePicker.TextColorProperty, static (RebindItem item) => item.Accent);
					return view;
				}
			case "TimePicker":
				{
					var view = new TimePicker { Format = "HH:mm" };
					view.SetBinding(TimePicker.TimeProperty, static (RebindItem item) => item.Time, BindingMode.OneWay);
					view.SetBinding(TimePicker.TextColorProperty, static (RebindItem item) => item.Accent);
					return view;
				}
			case "Picker":
				{
					var view = new Picker();
					view.SetBinding(Picker.ItemsSourceProperty, static (RebindItem item) => item.Choices);
					view.SetBinding(Picker.SelectedIndexProperty, static (RebindItem item) => item.Choice, BindingMode.OneWay);
					view.SetBinding(Picker.TextColorProperty, static (RebindItem item) => item.Accent);
					return view;
				}
			case "BoxView":
				{
					var view = new BoxView { CornerRadius = 6, HeightRequest = 32 };
					view.SetBinding(BoxView.ColorProperty, static (RebindItem item) => item.Accent);
					return view;
				}
			case "Border":
				{
					var view = new Border { Content = GlyphLabel() };
					view.SetBinding(Border.StrokeProperty, static (RebindItem item) => item.Solid);
					view.SetBinding(Border.StrokeShapeProperty, static (RebindItem item) => item.BorderShape);
					view.SetBinding(VisualElement.BackgroundProperty, static (RebindItem item) => item.Gradient);
					return view;
				}
			case "Frame":
				{
#pragma warning disable CS0618 // Measure the legacy control alongside Border.
					var view = new Frame { Content = GlyphLabel(), HasShadow = false, Padding = 0 };
					view.SetBinding(Frame.BorderColorProperty, static (RebindItem item) => item.Accent);
#pragma warning restore CS0618
					view.SetBinding(VisualElement.BackgroundColorProperty, static (RebindItem item) => item.Accent);
					return view;
				}
			case "ContentView":
				{
					var shadow = new Shadow { Offset = new Point(2, 2), Radius = 3 };
					shadow.SetBinding(Shadow.BrushProperty, static (RebindItem item) => item.Solid);
					var view = new ContentView { Content = GlyphLabel(), Shadow = shadow };
					view.SetBinding(VisualElement.BackgroundProperty, static (RebindItem item) => item.Gradient);
					view.SetBinding(VisualElement.RotationProperty, static (RebindItem item) => item.Rotation);
					return view;
				}
			case "Rectangle":
				return Fill(new Rectangle { RadiusX = 3, RadiusY = 3 }, gradient: true);
			case "Ellipse":
				return Fill(new Ellipse());
			case "Line":
				{
					var view = new Line { X1 = 2, Y1 = 2, X2 = 32, Y2 = 20, StrokeThickness = 2 };
					view.SetBinding(Shape.StrokeProperty, static (RebindItem item) => item.Solid);
					return view;
				}
			case "Path":
				{
					var view = new Path();
					view.SetBinding(Path.DataProperty, static (RebindItem item) => item.Geometry);
					return Fill(view);
				}
			case "Polygon":
				{
					var view = new Polygon();
					view.SetBinding(Polygon.PointsProperty, static (RebindItem item) => item.Points);
					return Fill(view);
				}
			case "Polyline":
				{
					var view = new Polyline { StrokeThickness = 2 };
					view.SetBinding(Polyline.PointsProperty, static (RebindItem item) => item.Points);
					view.SetBinding(Shape.StrokeProperty, static (RebindItem item) => item.Solid);
					return view;
				}
			case "RoundRectangle":
				return Fill(new RoundRectangle { CornerRadius = 6 });
			case "GraphicsView":
				{
					var view = new GraphicsView { HeightRequest = 32 };
					view.SetBinding(GraphicsView.DrawableProperty, static (RebindItem item) => item.Drawing);
					return view;
				}
			case "IndicatorView":
				{
					var view = new IndicatorView { Count = 5, IndicatorSize = 5 };
					view.SetBinding(IndicatorView.PositionProperty, static (RebindItem item) => item.Choice, BindingMode.OneWay);
					view.SetBinding(IndicatorView.SelectedIndicatorColorProperty, static (RebindItem item) => item.Accent);
					return view;
				}
			case "SwipeView":
				{
					var item = new SwipeItem();
					item.SetBinding(SwipeItem.TextProperty, static (RebindItem data) => data.Glyph);
					item.SetBinding(SwipeItem.BackgroundColorProperty, static (RebindItem data) => data.Accent);
					return new SwipeView { Content = TextLabel(), RightItems = new SwipeItems { item } };
				}
			case "RefreshView":
				{
					var view = new RefreshView { Content = Create("ScrollView"), InputTransparent = true };
					view.SetBinding(RefreshView.RefreshColorProperty, static (RebindItem item) => item.Accent);
					return view;
				}
			case "ScrollView":
				{
					var view = new ScrollView { Content = TextLabel(), Orientation = ScrollOrientation.Horizontal };
					view.SetBinding(VisualElement.BackgroundProperty, static (RebindItem item) => item.Gradient);
					return view;
				}
			case "Grid":
				{
					var grid = new Grid { ColumnDefinitions = { new(), new() } };
					var label = GlyphLabel();
					grid.Add(TextLabel(), 0, 0);
					grid.Add(label, 1, 0);
					label.SetBinding(VisualElement.IsVisibleProperty, static (RebindItem item) => item.On);
					return grid;
				}
			case "StackLayout":
				return PopulateStack(new StackLayout());
			case "HorizontalStackLayout":
				return PopulateStack(new HorizontalStackLayout());
			case "VerticalStackLayout":
				return PopulateStack(new VerticalStackLayout());
			case "CarouselView":
				{
					var view = new CarouselView
					{
						HeightRequest = 64,
						Loop = false,
						IsBounceEnabled = false,
						ItemTemplate = new DataTemplate(static () =>
						{
							var label = new Label();
							label.SetBinding(Label.TextProperty, static (string item) => item);
							return label;
						}),
					};
					view.SetBinding(ItemsView.ItemsSourceProperty, static (RebindItem item) => item.CarouselItems);
					return view;
				}
			case "Mixed":
				{
					var grid = new Grid { HeightRequest = 192, IsClippedToBounds = true };
					for (var i = 0; i < 6; i++)
					{
						grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
						grid.RowDefinitions.Add(new RowDefinition(new GridLength(32)));
					}
					for (var i = 0; i < MixedCases.Length; i++)
						grid.Add(Create(MixedCases[i]), i % 6, i / 6);
					return grid;
				}
			default:
				throw new ArgumentOutOfRangeException(nameof(scenario), scenario, "Unknown rebind scenario.");
		}
	}

	static Label TextLabel()
	{
		var label = new Label();
		label.SetBinding(Label.TextProperty, static (RebindItem item) => item.Title);
		label.SetBinding(Label.TextColorProperty, static (RebindItem item) => item.Accent);
		return label;
	}

	static Label GlyphLabel()
	{
		var label = new Label();
		label.SetBinding(Label.TextProperty, static (RebindItem item) => item.Glyph);
		return label;
	}

	static InputView BindInput(InputView view)
	{
		view.SetBinding(InputView.TextProperty, static (RebindItem item) => item.Title, BindingMode.OneWay);
		view.SetBinding(InputView.TextColorProperty, static (RebindItem item) => item.Accent);
		return view;
	}

	static Shape Fill(Shape view, bool gradient = false)
	{
		view.HeightRequest = 32;
		if (gradient)
			view.SetBinding(Shape.FillProperty, static (RebindItem item) => item.Gradient);
		else
			view.SetBinding(Shape.FillProperty, static (RebindItem item) => item.Solid);
		return view;
	}

	static Layout PopulateStack(Layout layout)
	{
		var label = GlyphLabel();
		label.SetBinding(VisualElement.IsVisibleProperty, static (RebindItem item) => item.On);
		layout.Add(TextLabel());
		layout.Add(label);
		return layout;
	}
}
