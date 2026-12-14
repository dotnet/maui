using System.Diagnostics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Primitives;

namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	const string FlexLayout2Switch = "Microsoft.Maui.RuntimeFeature.IsFlexLayout2Enabled";
	static bool _useFlexLayout2 = AppContext.TryGetSwitch(FlexLayout2Switch, out var enabled) && enabled;

	public MainPage()
	{
		InitializeComponent();

		Title = "FlexLayout issues";
		var menu = new VerticalStackLayout { Padding = 16, Spacing = 8 };
		var matrix = new Button { Text = "Open FlexLayout test matrix", AutomationId = "OpenFlexMatrix" };
		matrix.Clicked += async (_, _) => await Navigation.PushAsync(FlexMatrixPage());
		menu.Add(matrix);
		var lineControls = new Button { Text = "Open FlexLayout line controls", AutomationId = "OpenFlexLineControls" };
		lineControls.Clicked += async (_, _) => await Navigation.PushAsync(new ContentPage
		{
			Title = _useFlexLayout2 ? "Line controls (FlexLayout2)" : "Line controls (legacy)",
			Content = (View)((DataTemplate)Resources["FlexLineControls"]).CreateContent()
		});
		menu.Add(lineControls);
		var selection = new Microsoft.Maui.Controls.Switch { IsToggled = _useFlexLayout2, AutomationId = "UseFlexLayout2" };
		selection.Toggled += (_, args) => SelectFlexEngine(args.Value);
		Appearing += (_, _) => selection.IsToggled = _useFlexLayout2;
		menu.Add(new HorizontalStackLayout { Spacing = 8, Children = { new Label { Text = "Use FlexLayout2 engine" }, selection } });
		AddScenario(menu, "20837 - gaps", GapPage);
		AddScenario(menu, "23956 - centered child height", CenteredChildPage);
		AddScenario(menu, "22371 - growing wrapping text (Windows)", GrowingTextPage);
		AddScenario(menu, "20064 - image buttons in a grid", ImageButtonsPage);
		AddScenario(menu, "13133 - resize and add children (Windows)", ResizePage);
		AddScenario(menu, "8240 - Core IView defaults", CoreViewPage);
		AddScenario(menu, "6798 - repeated measurement", MeasurementPage);
		AddScenario(menu, "6796 - unconstrained wrapping", UnconstrainedPage);
		AddScenario(menu, "5697 - centered wrapped content", CenteredContentPage);
		Content = new ScrollView { Content = menu };
	}

	void AddScenario(VerticalStackLayout menu, string title, Func<Page> createPage)
	{
		var button = new Button { Text = title, AutomationId = $"Issue{title.Split(' ')[0]}" };
		button.Clicked += async (_, _) => await Navigation.PushAsync(createPage());
		menu.Add(button);
	}

	static void SelectFlexEngine(bool enabled)
	{
		_useFlexLayout2 = enabled;
		AppContext.SetSwitch(FlexLayout2Switch, enabled);
	}

	static FlexLayout CreateFlexLayout() => new FlexLayout();

	enum MatrixScenario { Baseline, Grow, Shrink, Basis, Order, Collapsed, Nested, Gaps, MaximumClamp, MinimumClamp }

	static Page FlexMatrixPage()
	{
		var direction = MatrixPicker("Direction", "MatrixDirection", Enum.GetValues<FlexDirection>(), FlexDirection.Row);
		var wrap = MatrixPicker("Wrap", "MatrixWrap", new[] { FlexWrap.NoWrap, FlexWrap.Wrap }, FlexWrap.NoWrap);
		var justify = MatrixPicker("JustifyContent", "MatrixJustify", Enum.GetValues<FlexJustify>(), FlexJustify.Start);
		var align = MatrixPicker("AlignItems", "MatrixAlign", new[]
		{
			FlexAlignItems.Start, FlexAlignItems.Center, FlexAlignItems.End, FlexAlignItems.Stretch
		}, FlexAlignItems.Start);
		var alignSelf = MatrixPicker("AlignSelf (B)", "MatrixAlignSelf", new[]
		{
			FlexAlignSelf.Auto, FlexAlignSelf.Start, FlexAlignSelf.Center, FlexAlignSelf.End, FlexAlignSelf.Stretch
		}, FlexAlignSelf.Auto);
		var scenario = MatrixPicker("Scenario", "MatrixScenario", Enum.GetValues<MatrixScenario>(), MatrixScenario.Baseline);
		var next = new Button { Text = "Next scenario", AutomationId = "NextFlexScenario" };
		next.Clicked += (_, _) => scenario.SelectedIndex = (scenario.SelectedIndex + 1) % scenario.ItemsSource.Count;
		var selection = new Microsoft.Maui.Controls.Switch { IsToggled = _useFlexLayout2, AutomationId = "MatrixUseFlexLayout2" };
		var previews = new VerticalStackLayout { Spacing = 4 };
		var stack = new VerticalStackLayout
		{
			Padding = 12,
			Spacing = 4,
			Children =
			{
				new HorizontalStackLayout { Children = { new Label { Text = "Use FlexLayout2 engine" }, selection } },
				new Label { Text = "The app-wide switch selects the engine for new layouts. Toggling recreates this preview." },
				next
			}
		};

		void Refresh()
		{
			var selectedDirection = (FlexDirection)direction.SelectedItem;
			var selectedWrap = (FlexWrap)wrap.SelectedItem;
			var selectedJustify = (FlexJustify)justify.SelectedItem;
			var selectedAlign = (FlexAlignItems)align.SelectedItem;
			var selectedSelf = (FlexAlignSelf)alignSelf.SelectedItem;
			var selectedScenario = (MatrixScenario)scenario.SelectedItem;
			string engine = _useFlexLayout2 ? "Opt-in engine" : "Legacy engine";
			Console.WriteLine($"SANDBOX: Flex matrix {selectedScenario}; {selectedDirection}/{selectedWrap}; {selectedJustify}/{selectedAlign}/{selectedSelf}; {engine}");
			previews.Clear();
			var preview = CreateMatrixPreview(selectedScenario, selectedDirection, selectedWrap, selectedJustify, selectedAlign, selectedSelf);
			preview.SizeChanged += (_, _) =>
			{
				if (preview.Width > 0 && preview.Height > 0)
				{
					var flex = (IFlexLayout)preview;
					var first = flex.GetFlexFrame(preview[0]);
					var second = flex.GetFlexFrame(preview[1]);
					Console.WriteLine($"SANDBOX: {engine} {selectedScenario} laid out {preview.Width}x{preview.Height}; gapX={second.X - first.Right}; first={first}; second={second}");
				}
			};
			previews.Add(new Label { Text = $"FlexLayout: {engine}", FontAttributes = FontAttributes.Bold });
			previews.Add(preview);
		}

		selection.Toggled += (_, args) =>
		{
			SelectFlexEngine(args.Value);
			Refresh();
		};
		foreach (var picker in new[] { scenario, direction, wrap, justify, align, alignSelf })
		{
			var row = new Grid { ColumnDefinitions = { new(130), new(GridLength.Star) } };
			row.Add(new Label { Text = picker.Title, VerticalOptions = LayoutOptions.Center });
			row.Add(picker, 1);
			stack.Add(row);
			picker.SelectedIndexChanged += (_, _) => Refresh();
		}
		stack.Add(previews);
		Refresh();
		return new ContentPage { Title = "FlexLayout test matrix", Content = new ScrollView { Content = stack } };
	}

	static Picker MatrixPicker<T>(string title, string id, T[] values, T selected) where T : struct, Enum =>
		new() { Title = title, AutomationId = id, ItemsSource = values, SelectedItem = selected };

	static FlexLayout CreateMatrixPreview(MatrixScenario scenario, FlexDirection direction,
		FlexWrap wrap, FlexJustify justify, FlexAlignItems align, FlexAlignSelf alignSelf)
	{
		var layout = new FlexLayout();
		layout.Direction = direction;
		layout.Wrap = wrap;
		layout.JustifyContent = justify;
		layout.AlignItems = align;
		layout.AlignContent = FlexAlignContent.Start;
		layout.HorizontalOptions = LayoutOptions.Start;
		layout.WidthRequest = 260;
		layout.HeightRequest = 140;
		layout.Padding = 4;
		layout.BackgroundColor = Colors.LightGray;
		if (scenario == MatrixScenario.Gaps)
			(layout.RowGap, layout.ColumnGap) = (8, 12);

		bool vertical = direction is FlexDirection.Column or FlexDirection.ColumnReverse;
		var colors = new[] { Colors.CornflowerBlue, Colors.Orange, Colors.MediumSeaGreen, Colors.Plum };
		for (int i = 0; i < colors.Length; i++)
		{
			View child = new Label
			{
				Text = ((char)('A' + i)).ToString(),
				FontSize = 14 + i * 2,
				TextColor = Colors.Black,
				BackgroundColor = colors[i],
				HorizontalTextAlignment = TextAlignment.Center,
				VerticalTextAlignment = TextAlignment.Center
			};
			if (scenario == MatrixScenario.Nested && i == 2)
			{
				child = new FlexLayout
				{
					BackgroundColor = colors[i],
					Children = { new Label { Text = "C1" }, new Label { Text = "C2" } }
				};
			}

			int basis = scenario switch
			{
				MatrixScenario.Grow or MatrixScenario.MaximumClamp => vertical ? 20 : 38,
				MatrixScenario.Shrink or MatrixScenario.MinimumClamp => vertical ? 44 : 82,
				_ => vertical ? 28 + i * 7 : 44 + i * 12
			};
			if (scenario is MatrixScenario.Grow or MatrixScenario.Shrink or MatrixScenario.MaximumClamp or MatrixScenario.MinimumClamp)
				FlexLayout.SetBasis(child, new FlexBasis(basis));
			else if (vertical)
				child.HeightRequest = basis;
			else
				child.WidthRequest = basis;

			if (i == 1)
				FlexLayout.SetAlignSelf(child, alignSelf);
			switch (scenario)
			{
				case MatrixScenario.Grow:
					FlexLayout.SetGrow(child, i + 1);
					break;
				case MatrixScenario.Shrink:
					FlexLayout.SetShrink(child, i);
					break;
				case MatrixScenario.Basis:
					FlexLayout.SetBasis(child, i == 0 ? new FlexBasis(0.35f, isRelative: true) : new FlexBasis(basis));
					break;
				case MatrixScenario.Order:
					FlexLayout.SetOrder(child, i == 2 ? -1 : i == 0 ? 1 : 0);
					break;
				case MatrixScenario.Collapsed:
					child.IsVisible = i != 1;
					break;
				case MatrixScenario.MaximumClamp:
					FlexLayout.SetGrow(child, 1);
					if (vertical && i < 2)
						child.MaximumHeightRequest = 22 + 7 * i;
					else if (!vertical && i < 2)
						child.MaximumWidthRequest = 42 + 14 * i;
					break;
				case MatrixScenario.MinimumClamp:
					if (vertical && i < 2)
						child.MinimumHeightRequest = 34 + 5 * i;
					else if (!vertical && i < 2)
						child.MinimumWidthRequest = 68 + 7 * i;
					break;
			}
			layout.Add(child);
		}
		return layout;
	}

	static Page GapPage()
	{
		var layout = CreateFlexLayout();
		layout.ColumnGap = 3;
		layout.RowGap = 8;
		layout.Wrap = FlexWrap.Wrap;
		layout.WidthRequest = 24;
		layout.AlignContent = FlexAlignContent.Start;
		layout.HorizontalOptions = LayoutOptions.Center;
		layout.VerticalOptions = LayoutOptions.Center;
		for (int i = 0; i < 6; i++)
			layout.Add(new BoxView { WidthRequest = 6, HeightRequest = 6, CornerRadius = 3, Color = Colors.DarkSlateGray });
		return new ContentPage { Title = "20837: 3 columns, 2 rows", Content = layout };
	}

	static Page CenteredChildPage()
	{
		static FlexLayout Row(FlexAlignItems alignment, Color color)
		{
			var layout = CreateFlexLayout();
			layout.AlignItems = alignment;
			layout.JustifyContent = FlexJustify.SpaceEvenly;
			layout.Opacity = .5;
			layout.Add(new Button { Text = $"FlexLayout AlignItems {alignment} Button", BackgroundColor = color });
			layout.Add(new Label { Text = $"FlexLayout AlignItems {alignment} Label", BackgroundColor = color, Padding = 12 });
			return layout;
		}

		var stack = new StackLayout();
		stack.Add(Row(FlexAlignItems.Center, Colors.Red));
		stack.Add(new HorizontalStackLayout { BackgroundColor = Colors.Gray, Padding = 10, Children = { new Label { Text = "HorizontalStackLayout" } } });
		stack.Add(Row(FlexAlignItems.Start, Colors.Gray));
		stack.Add(new Grid { BackgroundColor = Colors.Gray, Padding = 10, Children = { new Label { Text = "Grid" } } });
		stack.Add(Row(FlexAlignItems.Stretch, Colors.Gray));
		stack.Add(Row(FlexAlignItems.Center, Colors.Red));
		stack.Add(new Grid { BackgroundColor = Colors.Gray, Padding = 10, Children = { new Label { Text = "Grid" } } });
		stack.Add(Row(FlexAlignItems.Center, Colors.Red));
		return new ContentPage { Title = "23956", Content = new ScrollView { Content = stack } };
	}

	static Page GrowingTextPage()
	{
		var layout = CreateFlexLayout();
		layout.Wrap = FlexWrap.Wrap;
		var first = new VerticalStackLayout { Spacing = 8, Children =
		{
			new Label { Text = "This is a long looong looooong Text, please don't cut me off", LineBreakMode = LineBreakMode.CharacterWrap },
			new Label { Text = "Short Text" }
		} };
		var second = new VerticalStackLayout { Spacing = 8, Children = { new Label { Text = "Short Text" }, new Label { Text = "Short Text" } } };
		var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
		grid.Add(new Label { Text = "Look at my right neighbor" });
		grid.Add(new Button { Text = "I am the neighbor" }, 1);
		var third = new VerticalStackLayout { Spacing = 8, Children = { new Label { Text = "Short Text" }, grid } };
		var fourth = new VerticalStackLayout { Spacing = 8, Children = { new Label { Text = "Short Text" }, new Label { Text = "Short Text" } } };
		var fifth = new VerticalStackLayout { Spacing = 8, Children = { new Label { Text = "Short Text" }, new Button { Text = "This is a long looong looooong looooooong loooooooooong loooooooooooong Text" } } };
		foreach (var child in new[] { first, second, third, fourth, fifth })
		{
			FlexLayout.SetGrow(child, 1);
			layout.Add(child);
		}
		return new ContentPage { Title = "22371: resize the window", Content = layout };
	}

	static Page ImageButtonsPage()
	{
		var grid = new Grid
		{
			ColumnDefinitions = { new(), new(), new(), new() },
			RowDefinitions = { new(new GridLength(.8, GridUnitType.Star)), new(new GridLength(.2, GridUnitType.Star)) }
		};
		var layout = CreateFlexLayout();
		layout.HorizontalOptions = LayoutOptions.Start;
		layout.VerticalOptions = LayoutOptions.Start;
		for (int i = 0; i < 6; i++)
			layout.Add(new ImageButton { Source = "dotnet_bot.png" });
		grid.Add(layout, 0, 1);
		Grid.SetColumnSpan(layout, 4);
		return new ContentPage { Title = "20064: six image buttons", Content = grid };
	}

	static Page ResizePage()
	{
		var layout = CreateFlexLayout();
		layout.Direction = FlexDirection.Column;
		layout.JustifyContent = FlexJustify.SpaceEvenly;
		layout.Wrap = FlexWrap.Wrap;
		layout.Add(ResizeItem());
		layout.SizeChanged += (_, _) =>
		{
			if (layout.Width <= 550 || layout.Count > 90)
				return;
			for (int i = 0; i < 30; i++)
				layout.Add(ResizeItem());
		};
		return new ContentPage { Title = "13133: resize wider than 550", Content = layout };
	}

	static View ResizeItem()
	{
		var details = new Grid { RowDefinitions = { new(GridLength.Star), new(GridLength.Star) } };
		details.Add(new Label { Text = "Book Name" });
		details.Add(new Label { Text = "Book Description" }, 0, 1);
		var grid = new Grid { ColumnDefinitions = { new(50), new(GridLength.Star) } };
		grid.Add(new Image { Source = "dotnet_bot.png" });
		grid.Add(details, 1);
		return new StackLayout { WidthRequest = 320, Children = { grid } };
	}

	static Page CoreViewPage()
	{
		var root = new Grid();
		var layout = CreateFlexLayout();
		root.Add(layout);
		var child = new CoreOnlyView();
		layout.Add(child);
		return new ContentPage
		{
			Title = "8240",
			Content = new Label { Text = $"Core IView default Shrink: {layout.GetShrink(child)}; expected: 1.", Padding = 20 }
		};
	}

	static Page MeasurementPage()
	{
		var result = new Label { Text = "Run a repeated-measurement smoke test; compare using a benchmark, not this UI timer." };
		var button = new Button { Text = "Measure 100 children 100 times" };
		button.Clicked += (_, _) =>
		{
			var parent = new Grid();
			var layout = CreateFlexLayout();
			layout.Wrap = FlexWrap.Wrap;
			parent.Add(layout);
			for (int i = 0; i < 100; i++)
				layout.Add(new BoxView { WidthRequest = 20, HeightRequest = 20 });
			var stopwatch = Stopwatch.StartNew();
			for (int i = 0; i < 100; i++)
				((IFlexLayout)layout).CrossPlatformMeasure(300, double.PositiveInfinity);
			stopwatch.Stop();
			result.Text = $"100 measurements: {stopwatch.Elapsed.TotalMilliseconds:F1} ms";
		};
		return new ContentPage { Title = "6798", Content = new VerticalStackLayout { Padding = 20, Children = { button, result } } };
	}

	static Page UnconstrainedPage()
	{
		var layout = CreateFlexLayout();
		layout.Wrap = FlexWrap.Wrap;
		layout.AlignContent = FlexAlignContent.Start;
		layout.AlignItems = FlexAlignItems.Start;
		layout.Add(new BoxView { WidthRequest = 50, HeightRequest = 20, Color = Colors.Red });
		layout.Add(new BoxView { WidthRequest = 50, HeightRequest = 20, Color = Colors.Blue });
		return new ContentPage
		{
			Title = "6796: two boxes should be in one row",
			Content = new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = layout }
		};
	}

	static Page CenteredContentPage()
	{
		var layout = CreateFlexLayout();
		layout.Direction = FlexDirection.Row;
		layout.Wrap = FlexWrap.Wrap;
		layout.AlignContent = FlexAlignContent.Center;
		layout.Add(new Label { Text = "Welcome to", BackgroundColor = Colors.DarkBlue });
		layout.Add(new Image { Source = "dotnet_bot.png" });
		layout.Add(new Label { Text = ".NET MAUI", BackgroundColor = Colors.DarkOliveGreen });
		return new ContentPage { Title = "5697", Content = layout };
	}

	sealed class CoreOnlyView : IView
	{
		IElementHandler? IElement.Handler { get => Handler; set => Handler = (IViewHandler?)value; }
		public IViewHandler? Handler { get; set; }
		public IElement? Parent => null;
		public string AutomationId => string.Empty;
		public FlowDirection FlowDirection => FlowDirection.LeftToRight;
		public Microsoft.Maui.Primitives.LayoutAlignment HorizontalLayoutAlignment => Microsoft.Maui.Primitives.LayoutAlignment.Fill;
		public Microsoft.Maui.Primitives.LayoutAlignment VerticalLayoutAlignment => Microsoft.Maui.Primitives.LayoutAlignment.Fill;
		public Semantics? Semantics => null;
		public IShape? Clip => null;
		public IShadow? Shadow => null;
		public bool IsEnabled => true;
		public bool IsFocused { get; set; }
		public Visibility Visibility => Visibility.Visible;
		public double Opacity => 1;
		public Paint? Background => null;
		public Rect Frame { get; set; }
		public double Width => double.NaN;
		public double Height => double.NaN;
		public double MinimumWidth => 0;
		public double MinimumHeight => 0;
		public double MaximumWidth => double.PositiveInfinity;
		public double MaximumHeight => double.PositiveInfinity;
		public Thickness Margin => default;
		public Size DesiredSize => new(50, 20);
		public int ZIndex => 0;
		public bool InputTransparent => false;
		public double TranslationX => 0;
		public double TranslationY => 0;
		public double Scale => 1;
		public double ScaleX => 1;
		public double ScaleY => 1;
		public double Rotation => 0;
		public double RotationX => 0;
		public double RotationY => 0;
		public double AnchorX => .5;
		public double AnchorY => .5;
		public Size Arrange(Rect bounds) { Frame = bounds; return bounds.Size; }
		public Size Measure(double widthConstraint, double heightConstraint) => DesiredSize;
		public void InvalidateMeasure() { }
		public void InvalidateArrange() { }
		public bool Focus() => false;
		public void Unfocus() { }
	}
}