#if ANDROID
using System.Diagnostics;
using Android.Graphics;
using Android.Graphics.Drawables;
using AndroidX.AppCompat.Graphics.Drawable;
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
		try
		{
			MaterialButton platformButton = null;
			Bitmap iconBitmap = null;
			await WaitForConditionAsync(() =>
			{
				platformButton = _glyphButton.Handler?.PlatformView as MaterialButton;
				iconBitmap = GetIconBitmap(platformButton?.Icon);
				return iconBitmap is { IsRecycled: false };
			}, "The native button icon did not load.");

			var context = platformButton.Context;
			Glide.With(context).OnDestroy();
			var glide = Glide.Get(context);
			await WaitForConditionAsync(() =>
			{
				// A posted Glide recycle can return the bitmap to the pool after the first clear.
				glide.ClearMemory();
				return iconBitmap.IsRecycled;
			}, "Glide did not recycle the installed icon bitmap.");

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

#if ANDROID
	static Bitmap GetIconBitmap(Drawable drawable)
	{
		while (true)
		{
			switch (drawable)
			{
				case BitmapDrawable bitmapDrawable:
					return bitmapDrawable.Bitmap;
				case LayerDrawable { NumberOfLayers: 1 } layer:
					drawable = layer.GetDrawable(0);
					break;
				case DrawableWrapperCompat wrapper:
					drawable = wrapper.Drawable;
					break;
				default:
					return null;
			}
		}
	}

	static async Task WaitForConditionAsync(Func<bool> condition, string timeoutMessage)
	{
		var timer = Stopwatch.StartNew();
		while (!condition())
		{
			if (timer.Elapsed >= TimeSpan.FromSeconds(5))
				throw new TimeoutException(timeoutMessage);

			await Task.Delay(50);
		}
	}
#endif
}
