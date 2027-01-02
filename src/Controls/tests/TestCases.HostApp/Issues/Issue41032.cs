using System;
using Microsoft.Maui.Graphics;

namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 41032, "Long press GetPosition uses the same coordinate system as tap", PlatformAffected.Android | PlatformAffected.UWP)]
public class Issue41032 : ContentPage
{
	public Issue41032()
	{
		var root = new Grid
		{
			Padding = new Thickness(0, 150, 0, 0),
			RowDefinitions =
			{
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto)
			}
		};
		var target = new Border
		{
			AutomationId = "GestureTarget",
			Background = Colors.CornflowerBlue,
			WidthRequest = 200,
			HeightRequest = 200,
			HorizontalOptions = LayoutOptions.Start,
			Margin = new Thickness(100, 0, 0, 0)
		};
		var tapPositions = new Label
		{
			AutomationId = "TapPositions",
			Text = "Tap: pending"
		};
		var longPressPositions = new Label
		{
			AutomationId = "LongPressPositions",
			Text = "Long press: pending"
		};
		var deferredLongPressPositions = new Label
		{
			AutomationId = "DeferredLongPressPositions",
			Text = "Deferred: pending"
		};
		LongPressedEventArgs savedLongPressArgs = null;
		var tapGesture = new TapGestureRecognizer();
		tapGesture.Tapped += (_, args) =>
		{
			tapPositions.Text = FormatPositions(
				args.GetPosition(null),
				args.GetPosition(target),
				args.GetPosition(root));
		};
		target.GestureRecognizers.Add(tapGesture);

		var longPressGesture = new LongPressGestureRecognizer();
		longPressGesture.LongPressed += (_, args) =>
		{
			savedLongPressArgs = args;
			longPressPositions.Text = FormatPositions(
				args.GetPosition(null),
				args.GetPosition(target),
				args.GetPosition(root));
		};
		target.GestureRecognizers.Add(longPressGesture);

		var moveTargetButton = new Button
		{
			AutomationId = "MoveGestureTarget",
			Text = "Move target"
		};
		moveTargetButton.Clicked += (_, _) => target.TranslationX += 10;

		var readSavedPositionsButton = new Button
		{
			AutomationId = "ReadSavedLongPressPositions",
			Text = "Read saved long-press positions"
		};
		readSavedPositionsButton.Clicked += (_, _) =>
		{
			deferredLongPressPositions.Text = savedLongPressArgs is { } args
				? FormatPositions(
					args.GetPosition(null),
					args.GetPosition(target),
					args.GetPosition(root))
				: "Deferred: no long press captured";
		};

		root.Children.Add(target);
		var results = new VerticalStackLayout
		{
			Children =
			{
				tapPositions,
				longPressPositions,
				moveTargetButton,
				readSavedPositionsButton,
				deferredLongPressPositions
			}
		};
		Grid.SetRow(results, 1);
		root.Children.Add(results);

		Content = root;
	}

	static string FormatPositions(Point? window, Point? target, Point? root) =>
		$"{FormatPosition(window)}|{FormatPosition(target)}|{FormatPosition(root)}";

	static string FormatPosition(Point? point) => point is { } value
		? FormattableString.Invariant($"{value.X:F1},{value.Y:F1}")
		: "null";
}
