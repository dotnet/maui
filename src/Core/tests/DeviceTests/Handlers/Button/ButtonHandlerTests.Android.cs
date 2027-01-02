using System;
using System.Threading.Tasks;
using Android.Graphics.Drawables;
using Android.Text;
using AndroidX.AppCompat.Widget;
using AndroidX.Core.Widget;
using Google.Android.Material.Button;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using AColor = Android.Graphics.Color;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ButtonHandlerTests
	{
		[Fact(DisplayName = "Button has Ripple Effect")]
		public async Task ButtonRippleEffect()
		{
			var layout = new LayoutStub();

			var button = new ButtonStub
			{
				Text = "Text",
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Orange),
			};

			layout.Add(button);

			var clicked = false;

			button.Clicked += delegate
			{
				clicked = true;
			};

			await PerformClick(button);

			Assert.True(clicked);

			await AttachAndRun(button, async (handler) =>
			{
				await Task.Delay(100);

				var hasRipple = GetNativeHasRippleDrawable(handler);
				Assert.True(hasRipple);
			});
		}

		[Fact(DisplayName = "IsVisible updates Correctly")]
		public async Task IsVisibleUpdatesCorrectly()
		{
			var expected = Colors.Red;

			var layout = new LayoutStub();

			var hiddenButton = new ButtonStub
			{
				Text = "Text",
				TextColor = expected,
				Visibility = Visibility.Collapsed,
			};

			var button = new ButtonStub
			{
				Text = "Change IsVisible"
			};

			layout.Add(hiddenButton);
			layout.Add(button);

			var clicked = false;

			button.Clicked += delegate
			{
				hiddenButton.Visibility = Visibility.Visible;
				clicked = true;
			};

			await PerformClick(button);

			Assert.True(clicked);

			var result = await GetValueAsync(hiddenButton, GetVisibility);
			Assert.Equal(hiddenButton.Visibility, result);

			await ValidateHasColor(hiddenButton, expected);
		}

		[Fact(DisplayName = "CharacterSpacing Initializes Correctly")]
		public async Task CharacterSpacingInitializesCorrectly()
		{
			var xplatCharacterSpacing = 4;

			var button = new ButtonStub()
			{
				CharacterSpacing = xplatCharacterSpacing,
				Text = "Test"
			};

			float expectedValue = button.CharacterSpacing.ToEm();

			var values = await GetValueAsync(button, (handler) =>
			{
				return new
				{
					ViewValue = button.CharacterSpacing,
					PlatformViewValue = GetNativeCharacterSpacing(handler)
				};
			});

			Assert.Equal(xplatCharacterSpacing, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue, EmCoefficientPrecision);
		}

		[Theory(DisplayName = "CornerRadius Initializes Correctly"
#if __ANDROID_23__
			, Skip = "Failing on Android 23"
#endif
		)]
		[InlineData(0, 0)]
		[InlineData(5, 5)]
		public async Task CornerRadiusInitializesCorrectly(int viewRadius, int platformViewRadius)
		{
			var button = new ButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Orange),
				ImageSource = new FileImageSourceStub("black.png"),
				CornerRadius = viewRadius
			};

			var values = await GetValueAsync(button, (handler) =>
			{
				return new
				{
					ViewValue = button.CornerRadius,
					PlatformViewValue = GetNativeCornerRadius(handler)
				};
			});

			Assert.Equal(viewRadius, values.ViewValue);
			Assert.Equal(platformViewRadius, values.PlatformViewValue);
		}

		[Theory]
		[InlineData("red.png", "#FF0000")]
		[InlineData("green.png", "#00FF00")]
		public async Task ImageSourceUpdatesCorrectly(string filename, string colorHex)
		{
			var image = new ButtonStub
			{
				ImageSource = new FileImageSourceStub("black.png"),
			};

			// Update the Button Icon
			image.ImageSource = new FileImageSourceStub(filename);

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(image);

				await AssertEventually(() => ImageSourceLoaded(handler));

				var expectedColor = Color.FromArgb(colorHex);
				await handler.PlatformView.AssertContainsColor(expectedColor, MauiContext);
			});
		}

		[Fact]
		public async Task ClearingBackgroundRestoresThemeColorAndReusesItOnRemap()
		{
			var button = new ButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 12,
			};
			var handler = await CreateHandlerAsync(button);

			await InvokeOnMainThreadAsync(() =>
			{
				var platformView = handler.PlatformView;
				using var reference = new MaterialButton(platformView.Context!);
				var expectedColor = reference.BackgroundTintList?.GetColorForState([global::Android.Resource.Attribute.StateEnabled], AColor.Black)
					?? AColor.Black.ToArgb();

				button.Background = null;
				handler.UpdateValue(nameof(IView.Background));

				Assert.True(platformView.TryGetMauiBackground(out _, out _, out var fill, out _, out _));
				Assert.Equal(expectedColor, fill.Color?.DefaultColor);

				handler.UpdateValue(nameof(IView.Background));

				Assert.True(platformView.TryGetMauiBackground(out _, out _, out var remappedFill, out _, out _));
				Assert.Same(fill, remappedFill);

				button.CornerRadius = new CornerRadius(4, 8, 12, 16);
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.NotNull(fill.GetCornerRadii());

				button.CornerRadius = 12;
				handler.UpdateValue(nameof(IView.Background));

				Assert.True(platformView.TryGetMauiBackground(out _, out _, out var uniformFill, out _, out _));
				Assert.Null(uniformFill.GetCornerRadii());
			});
		}

		[Fact(DisplayName = "Per-corner CornerRadius rounds each corner of the background")]
		public async Task PerCornerRadiusRoundsEachCorner()
		{
			var button = new ButtonStub
			{
				Background = new SolidPaint(Colors.Red),
				CornerRadius = new CornerRadius(4, 8, 12, 16),
			};

			var handler = await CreateHandlerAsync(button);

			await InvokeOnMainThreadAsync(() =>
			{
				var context = MauiContext.Context;
				float Px(double radius) => (int)context.ToPixels(radius);

				// GradientDrawable orders the pairs top-left, top-right, bottom-right, bottom-left.
				var expected = new[] { Px(4), Px(4), Px(8), Px(8), Px(16), Px(16), Px(12), Px(12) };

				Assert.True(handler.PlatformView.TryGetMauiBackground(out _, out _, out var background, out var stroke, out var mask));
				Assert.Equal(expected, background.GetCornerRadii());
				Assert.Equal(expected, stroke.GetCornerRadii());
				Assert.Equal(expected, mask.GetCornerRadii());
			});
		}

		[Fact(DisplayName = "Going back to a uniform CornerRadius clears the per-corner radii")]
		public async Task UniformRadiusReplacesPerCornerRadius()
		{
			var button = new ButtonStub
			{
				Background = new SolidPaint(Colors.Red),
				CornerRadius = new CornerRadius(4, 8, 12, 16),
			};

			var handler = await CreateHandlerAsync(button);

			await InvokeOnMainThreadAsync(() =>
			{
				button.CornerRadius = 10;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				handler.UpdateValue(nameof(IView.Background));

				var expected = (int)MauiContext.Context.ToPixels(10);

				Assert.True(handler.PlatformView.TryGetMauiBackground(out _, out _, out var background, out var stroke, out var mask));
				Assert.Null(background.GetCornerRadii());
				Assert.Equal(expected, background.CornerRadius);
				Assert.Null(stroke.GetCornerRadii());
				Assert.Equal(expected, stroke.CornerRadius);
				Assert.Null(mask.GetCornerRadii());
				Assert.Equal(expected, mask.CornerRadius);
			});
		}

		[Fact]
		public async Task NativeButtonRestoresTheSameUniformRadiusAfterPerCornerRadius()
		{
			var button = new ButtonStub { CornerRadius = 12 };
			var handler = await CreateHandlerAsync(button);

			await InvokeOnMainThreadAsync(() =>
			{
				var platformView = handler.PlatformView;
				var expected = (float)(int)MauiContext.Context.ToPixels(12);
				var bounds = new global::Android.Graphics.RectF(0, 0, expected * 4, expected * 4);

				Assert.Equal(expected, platformView.ShapeAppearanceModel.TopRightCornerSize.GetCornerSize(bounds));
				button.CornerRadius = new CornerRadius(12, 0, 12, 0);
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Equal(0f, platformView.ShapeAppearanceModel.TopRightCornerSize.GetCornerSize(bounds));

				button.CornerRadius = 12;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				var shape = platformView.ShapeAppearanceModel;
				Assert.Equal(expected, shape.TopLeftCornerSize.GetCornerSize(bounds));
				Assert.Equal(expected, shape.TopRightCornerSize.GetCornerSize(bounds));
				Assert.Equal(expected, shape.BottomLeftCornerSize.GetCornerSize(bounds));
				Assert.Equal(expected, shape.BottomRightCornerSize.GetCornerSize(bounds));
			});
		}

		AppCompatButton GetNativeButton(ButtonHandler buttonHandler) =>
			buttonHandler.PlatformView;

		string GetNativeText(ButtonHandler buttonHandler) =>
			GetNativeButton(buttonHandler).Text;

		int GetNativeCornerRadius(ButtonHandler buttonHandler)
		{
			var appCompatButton = GetNativeButton(buttonHandler);

			if (appCompatButton.Background is RippleDrawable rippleDrawable)
			{
				const int BackgroundDrawableId = 999;
				var background = rippleDrawable.FindDrawableByLayerId(BackgroundDrawableId) as GradientDrawable;

				if (background != null)
				{
					return (int)MauiContext.Context.FromPixels(background.CornerRadius);
				}
			}

			return -1;
		}

		Color GetNativeTextColor(ButtonHandler buttonHandler)
		{
			int currentTextColorInt = GetNativeButton(buttonHandler).CurrentTextColor;
			AColor currentTextColor = new AColor(currentTextColorInt);

			return currentTextColor.ToColor();
		}

		Thickness GetNativePadding(ButtonHandler buttonHandler)
		{
			var appCompatButton = GetNativeButton(buttonHandler);

			return new Thickness(
				appCompatButton.PaddingLeft,
				appCompatButton.PaddingTop,
				appCompatButton.PaddingRight,
				appCompatButton.PaddingBottom);
		}

		Task PerformClick(IButton button)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				GetNativeButton(CreateHandler(button)).PerformClick();
			});
		}

		double GetNativeCharacterSpacing(ButtonHandler buttonHandler)
		{
			var button = GetNativeButton(buttonHandler);

			if (button != null)
			{
				return button.LetterSpacing;
			}

			return -1;
		}

		bool ImageSourceLoaded(ButtonHandler buttonHandler)
		{
			var image = buttonHandler.PlatformView.Icon ??
#pragma warning disable CS0618 // Type or member is obsolete
						TextViewCompat.GetCompoundDrawablesRelative(buttonHandler.PlatformView)[3];
#pragma warning restore CS0618 // Type or member is obsolete

			return image != null;
		}

		TextUtils.TruncateAt GetNativeLineBreakMode(ButtonHandler buttonHandler) =>
			GetNativeButton(buttonHandler).Ellipsize;

		bool GetNativeHasRippleDrawable(ButtonHandler buttonHandler)
		{
			var button = buttonHandler.PlatformView;

			if (button is null)
				return false;

			var rippleDrawable = button.Background as RippleDrawable;

			return rippleDrawable is not null;
		}
	}
}