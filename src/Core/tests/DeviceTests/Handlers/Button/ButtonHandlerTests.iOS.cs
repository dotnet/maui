using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ButtonHandlerTests
	{
		[Fact(DisplayName = "CharacterSpacing Initializes Correctly")]
		public async Task CharacterSpacingInitializesCorrectly()
		{
			string originalText = "Test";
			var xplatCharacterSpacing = 4;

			var button = new ButtonStub()
			{
				CharacterSpacing = xplatCharacterSpacing,
				Text = originalText
			};

			var values = await GetValueAsync(button, (handler) =>
			{
				return new
				{
					ViewValue = button.CharacterSpacing,
					PlatformViewValue = GetNativeCharacterSpacing(handler)
				};
			});

			Assert.Equal(xplatCharacterSpacing, values.ViewValue);
			Assert.Equal(xplatCharacterSpacing, values.PlatformViewValue);
		}

		[Fact(DisplayName = "CharacterSpacing Initializes Correctly")]
		public async Task CharacterSpacingAndTextColorInitializesCorrectly()
		{
			string originalText = "Test";
			var xplatCharacterSpacing = 4;
			var color = Colors.HotPink;

			var button = new ButtonStub()
			{
				CharacterSpacing = xplatCharacterSpacing,
				TextColor = color,
				Text = originalText
			};

			var values = await GetValueAsync(button, (handler) =>
			{
				return new
				{
					ViewValue = button.CharacterSpacing,
					PlatformViewValue = GetNativeCharacterSpacing(handler)
				};
			});

			var colorvalues = await GetValueAsync(button, (handler) =>
			{
				return new
				{
					ViewValue = button.TextColor,
					PlatformViewValue = GetNativeTextColor(handler)
				};
			});

			Assert.Equal(xplatCharacterSpacing, values.ViewValue);
			Assert.Equal(xplatCharacterSpacing, values.PlatformViewValue);

			Assert.Equal(color, colorvalues.ViewValue);
			Assert.Equal(color, colorvalues.PlatformViewValue);
		}

		[Fact(DisplayName = "CharacterSpacing updates size Correctly")]
		public async Task CharacterSpacingUpdatesSizeCorrectly()
		{
			string originalText = "Loren ipsum";

			var button = new ButtonStub()
			{
				CharacterSpacing = 4,
				Text = originalText
			};

			double newCharacterSpacing = 14;

			var handler = await CreateHandlerAsync(button);

			await InvokeOnMainThreadAsync(async () =>
			{
				await handler.PlatformView.AttachAndRun(() =>
				{
					// Buttons with a UIButtonConfiguration respect the width constraint, so measure the unconstrained size.
					var unconstrained = new CoreGraphics.CGSize(nfloat.MaxValue, nfloat.MaxValue);
					double previousWidth = handler.PlatformView.SizeThatFits(unconstrained).Width;

					button.CharacterSpacing = newCharacterSpacing;
					handler.UpdateValue(nameof(ILabel.CharacterSpacing));

					var platformCharacterSpacing = GetNativeCharacterSpacing(handler);
					Assert.Equal(newCharacterSpacing, platformCharacterSpacing);

					double newWidth = handler.PlatformView.SizeThatFits(unconstrained).Width;
					Assert.True(newWidth > previousWidth);
				});
			});
		}

		[Fact(DisplayName = "Font Size Updates Correctly With CharacterSpacing")]
		public async Task FontSizeUpdatesCorrectlyWithCharacterSpacing()
		{
			var button = new ButtonStub()
			{
				CharacterSpacing = 4,
				Font = Font.SystemFontOfSize(8, enableScaling: false),
				Text = "Test"
			};

			var handler = await CreateHandlerAsync(button);

			await InvokeOnMainThreadAsync(() =>
			{
				button.Font = Font.SystemFontOfSize(24, enableScaling: false);
				handler.UpdateValue(nameof(ITextStyle.Font));

				Assert.Equal(24, GetNativeTitleFontSize(handler));
				Assert.Equal(4, GetNativeCharacterSpacing(handler));
			});
		}

		[Fact(DisplayName = "Default Accessibility Traits Don't Change")]
		[InlineData()]
		public async Task ValidateDefaultAccessibilityTraits()
		{
			var view = new ButtonStub();
			var trait = await GetValueAsync((IView)view,
				handler =>
				{
					// Accessibility Traits don't initialize until after
					// a UIView is added to the visual hierarchy so we are just 
					// initializing here and then validating that the value doesn't get cleared

					handler.PlatformView.AccessibilityTraits = UIAccessibilityTrait.Button;
					view.Semantics.Hint = "Test Hint";
					view.Handler.UpdateValue("Semantics");
					return handler.PlatformView.AccessibilityTraits;
				});

			Assert.Equal(UIAccessibilityTrait.Button, trait);
		}

		bool ImageSourceLoaded(ButtonHandler buttonHandler) =>
			buttonHandler.PlatformView.ImageView.Image != null;

		UIButton GetNativeButton(ButtonHandler buttonHandler) =>
			(UIButton)buttonHandler.PlatformView;

		string GetNativeText(ButtonHandler buttonHandler) =>
			GetNativeButton(buttonHandler).CurrentTitle;

		Color GetNativeTextColor(ButtonHandler buttonHandler) =>
			GetNativeButton(buttonHandler).CurrentTitleColor.ToColor();

		UIEdgeInsets GetNativePadding(ButtonHandler buttonHandler)
		{
			var button = GetNativeButton(buttonHandler);
			var insets = button.Configuration.ContentInsets;
			var rtl = button.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;
			return new UIEdgeInsets(insets.Top, rtl ? insets.Trailing : insets.Leading, insets.Bottom, rtl ? insets.Leading : insets.Trailing);
		}

		Task PerformClick(IButton button)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				GetNativeButton(CreateHandler(button)).SendActionForControlEvents(UIControlEvent.TouchUpInside);
			});
		}

		double GetNativeCharacterSpacing(ButtonHandler buttonHandler)
		{
			var button = GetNativeButton(buttonHandler);

			var attributedText = button.GetAttributedTitle(UIControlState.Normal);

			return attributedText.GetCharacterSpacing();
		}

		double GetNativeTitleFontSize(ButtonHandler buttonHandler)
		{
			var button = GetNativeButton(buttonHandler);

			// UIButton renders the attributed title (set by CharacterSpacing) instead of TitleLabel.Font
			var attributedTitle = button.GetAttributedTitle(UIControlState.Normal);
			if (attributedTitle?.Length > 0 && attributedTitle.GetAttribute(UIStringAttributeKey.Font, 0, out _) is UIFont font)
				return font.PointSize;

			return button.TitleLabel.Font.PointSize;
		}

		[Fact(DisplayName = "Per-corner CornerRadius masks the button and draws its stroke")]
		public async Task PerCornerRadiusMasksButton()
		{
			var button = new ButtonStub
			{
				StrokeColor = Colors.Blue,
				StrokeThickness = 2,
				CornerRadius = new CornerRadius(4, 8, 12, 16),
			};

			var handler = await CreateHandlerAsync(button);

			await InvokeOnMainThreadAsync(() =>
			{
				var layer = handler.PlatformView.Layer;

				var mask = Assert.IsType<CoreAnimation.CAShapeLayer>(layer.Mask);
				Assert.Equal("MauiButtonCornerMask", mask.Name);

				// The layer border would be clipped at the masked corners, so a shape layer draws the stroke.
				Assert.Equal(0, (double)layer.BorderWidth);
				Assert.Equal(0, (double)layer.CornerRadius);
				var stroke = Assert.Single(layer.Sublayers ?? [], l => l.Name == "MauiButtonCornerStroke");
				Assert.Equal(2, (double)Assert.IsType<CoreAnimation.CAShapeLayer>(stroke).LineWidth);
			});
		}

		[Fact(DisplayName = "Going back to a uniform CornerRadius restores the layer border")]
		public async Task UniformRadiusRemovesCornerMask()
		{
			var button = new ButtonStub
			{
				StrokeColor = Colors.Blue,
				StrokeThickness = 2,
				CornerRadius = new CornerRadius(4, 8, 12, 16),
			};

			var handler = await CreateHandlerAsync(button);

			await InvokeOnMainThreadAsync(() =>
			{
				button.CornerRadius = 10;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));

				var layer = handler.PlatformView.Layer;
				Assert.Null(layer.Mask);
				Assert.DoesNotContain(layer.Sublayers ?? [], l => l.Name == "MauiButtonCornerStroke");
				Assert.Equal(10, (double)layer.CornerRadius);
				Assert.Equal(2, (double)layer.BorderWidth);
			});
		}

		[Fact]
		public async Task ClearingMaskedStrokeRestoresNativeBorder()
		{
			var button = new ButtonStub { CornerRadius = 12, StrokeThickness = -1 };
			var handler = await CreateHandlerAsync(button);

			await InvokeOnMainThreadAsync(() =>
			{
				var layer = handler.PlatformView.Layer;
				layer.BorderColor = Colors.Green.ToCGColor();
				layer.BorderWidth = 1;
				var nativeColor = layer.BorderColor;

				void SetStroke(Color color, double width)
				{
					button.StrokeColor = color;
					button.StrokeThickness = width;
					handler.UpdateValue(nameof(IButtonStroke.StrokeColor));
					handler.UpdateValue(nameof(IButtonStroke.StrokeThickness));
				}

				SetStroke(Colors.Blue, 6);
				button.CornerRadius = new CornerRadius(4, 8, 12, 16);
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				var stroke = Assert.IsType<CoreAnimation.CAShapeLayer>(
					Assert.Single(layer.Sublayers ?? [], l => l.Name == "MauiButtonCornerStroke"));
				SetStroke(Colors.Red, 2);
				Assert.Equal(2, (double)stroke.LineWidth);

				SetStroke(null, -1);
				Assert.Equal(nativeColor, stroke.StrokeColor);
				Assert.Equal(1, (double)stroke.LineWidth);

				button.CornerRadius = 12;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Equal(nativeColor, layer.BorderColor);
				Assert.Equal(1, (double)layer.BorderWidth);
			});
		}

		[Fact(DisplayName = "An all-default per-corner CornerRadius keeps the native shape")]
		public async Task AllDefaultCornersDoNotMaskButton()
		{
			var button = new ButtonStub
			{
				CornerRadius = new CornerRadius(-1, -2, -1, -1),
			};

			var handler = await CreateHandlerAsync(button);

			await InvokeOnMainThreadAsync(() =>
			{
				var layer = handler.PlatformView.Layer;
				Assert.Null(layer.Mask);
				Assert.DoesNotContain(layer.Sublayers ?? [], l => l.Name == "MauiButtonCornerStroke");
			});
		}

		[Fact(DisplayName = "A gradient follows the button between uniform and per-corner radii")]
		public async Task GradientRefreshesWhenSwitchingCornerMask()
		{
			var button = new ButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				StrokeColor = Colors.Green,
				StrokeThickness = 2,
				CornerRadius = 10,
			};

			var handler = await CreateHandlerAsync(button);

			await InvokeOnMainThreadAsync(() =>
			{
				CoreAnimation.CALayer GetGradient() =>
					Assert.Single(handler.PlatformView.Layer.Sublayers ?? [], l => l.Name == "MauiBackgroundLayer");

				Assert.Equal(10, (double)GetGradient().CornerRadius);
				Assert.Equal(2, (double)GetGradient().BorderWidth);

				// Under a corner mask the gradient is clipped by the mask and must not draw its own border.
				button.CornerRadius = new CornerRadius(4, 8, 12, 16);
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.NotNull(handler.PlatformView.Layer.Mask);
				Assert.Equal(0, (double)GetGradient().CornerRadius);
				Assert.Equal(0, (double)GetGradient().BorderWidth);

				// Back to uniform: the mask is gone, so the gradient is rounded and bordered again.
				button.CornerRadius = 10;
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Null(handler.PlatformView.Layer.Mask);
				Assert.Equal(10, (double)GetGradient().CornerRadius);
				Assert.Equal(2, (double)GetGradient().BorderWidth);
			});
		}

		UILineBreakMode GetNativeLineBreakMode(ButtonHandler buttonHandler) =>
			GetNativeButton(buttonHandler).TitleLabel.LineBreakMode;
	}
}