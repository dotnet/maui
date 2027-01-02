using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui;

namespace Maui.Controls.Sample.Issues
{
	[Issue(IssueTracker.Github, 41589, "GraphicsView mirrors its content in RTL on Android", PlatformAffected.Android)]
	public class Issue41589 : ContentPage
	{
		public Issue41589()
		{
			var defaultView = new GraphicsView
			{
				Drawable = new MarkerTextDrawable(),
				WidthRequest = 240,
				HeightRequest = 80,
				FlowDirection = FlowDirection.RightToLeft,
				AutomationId = "Issue41589DefaultView"
			};

			var mirroredView = new GraphicsView
			{
				Drawable = new MarkerTextDrawable(),
				WidthRequest = 240,
				HeightRequest = 80,
				FlowDirection = FlowDirection.RightToLeft,
				MirrorContentForRtl = true,
				AutomationId = "Issue41589MirroredView"
			};

			Content = new VerticalStackLayout
			{
				Spacing = 20,
				Children =
				{
					new Label
					{
						Text = "Default (MirrorContentForRtl = false): text reads normally",
						AutomationId = "Issue41589DefaultLabel"
					},
					defaultView,
					new Label
					{
						Text = "MirrorContentForRtl = true: content is mirrored in RTL",
						AutomationId = "Issue41589MirroredLabel"
					},
					mirroredView
				}
			};
		}

		class MarkerTextDrawable : IDrawable
		{
			public void Draw(ICanvas canvas, RectF dirtyRect)
			{
				// Red marker at the top-left corner of the view. It appears on the right when mirrored.
				canvas.FillColor = Colors.Red;
				canvas.FillRectangle(0, 0, 20, 20);

				canvas.FontColor = Colors.Black;
				canvas.FontSize = 20;
				canvas.DrawString("ABC 123", 30, 40, HorizontalAlignment.Left);
			}
		}
	}
}
