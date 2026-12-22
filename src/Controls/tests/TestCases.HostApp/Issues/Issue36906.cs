#if ANDROID
using Android.Graphics;
using Bumptech.Glide;
using Google.Android.Material.Button;
#endif
namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 36906, "[Android] Button icons crash with \"Canvas: trying to use a recycled bitmap\" after Glide clears the request", PlatformAffected.Android)]
public class Issue36906 : TestContentPage
{
	Button _glyphButton;
	Label _resultLabel;

	protected override void Init()
	{
		_glyphButton = new Button
		{
			AutomationId = "GlyphButton",
			Text = "Glyph",
			ImageSource = new FontImageSource { FontFamily = "OpenSansRegular", Glyph = "A", Size = 35, Color = Colors.Red }
		};

		_resultLabel = new Label { AutomationId = "ResultLabel", Text = "Waiting" };

		var clearButton = new Button { AutomationId = "ClearGlideButton", Text = "Clear Glide" };
		clearButton.Clicked += OnClearGlideClicked;

		Content = new VerticalStackLayout
		{
			Padding = new Thickness(30, 0),
			Spacing = 25,
			Children = { _glyphButton, clearButton, _resultLabel }
		};
	}

	async void OnClearGlideClicked(object sender, EventArgs e)
	{
#if ANDROID
		var platformButton = (MaterialButton)_glyphButton.Handler.PlatformView;
		var context = platformButton.Context;

		Glide.With(context).OnDestroy();
		Glide.Get(context).ClearMemory();
		Glide.Get(context).ClearMemory();

		// Glide recycles the cleared bitmaps on a posted message.
		await Task.Delay(1000);

		try
		{
			using var bitmap = Bitmap.CreateBitmap(platformButton.Width, platformButton.Height, Bitmap.Config.Argb8888);
			using var canvas = new Canvas(bitmap);
			platformButton.Draw(canvas);
			_resultLabel.Text = "Drawn";
		}
		catch (Exception ex)
		{
			_resultLabel.Text = $"Crashed: {ex.Message}";
		}
#else
		await Task.CompletedTask;
#endif
	}
}
