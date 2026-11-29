using System;
using System.Linq;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ButtonHandlerTests
	{
		[Theory]
		[InlineData(10, true)]
		[InlineData(-1, false)]
		public Task CornerRadiusMapperDoesNotRunOnResizeWithOptOutOrUnsetRadius(int radius, bool optOut) =>
			InvokeOnMainThreadAsync(() =>
			{
				var mapCount = 0;
				var mapper = new PropertyMapper<IButton, IButtonHandler>(ButtonHandler.Mapper);
				mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius), (_, _) => mapCount++);

				var switchName = ButtonCornerRadiusLayout.DisableResizeMappingSwitch;
				AppContext.TryGetSwitch(switchName, out var previousValue);
				ButtonHandler handler;
				try
				{
					AppContext.SetSwitch(switchName, optOut);
					handler = new ButtonHandler(mapper);
				}
				finally
				{
					AppContext.SetSwitch(switchName, previousValue);
				}

				InitializeViewHandler(new ButtonStub { CornerRadius = radius, DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50) }, handler);
				var initialMapCount = mapCount;
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 80, 40));

				var wrapper = Assert.IsAssignableFrom<WrapperView>(handler.ContainerView);
				wrapper.Bounds = new CGRect(0, 0, 120, 60);
				wrapper.SetNeedsLayout();
				wrapper.LayoutIfNeeded();

				Assert.Equal(initialMapCount, mapCount);
				handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
				Assert.Equal(initialMapCount + 1, mapCount);
			});

		[Fact]
		public Task PlatformArrangeAllowsDisconnectFromFrameCommand() => InvokeOnMainThreadAsync(() =>
		{
			var disconnectDuringFrame = false;
			var commandMapper = new CommandMapper<IButton, IButtonHandler>(ButtonHandler.CommandMapper);
			commandMapper.AppendToMapping(nameof(IView.Frame), (handler, _, _) =>
			{
				if (disconnectDuringFrame)
					handler.DisconnectHandler();
			});
			var handler = new ButtonHandler(null, commandMapper);
			InitializeViewHandler(new ButtonStub { DesiredSize = new Microsoft.Maui.Graphics.Size(40, 40) }, handler);
			disconnectDuringFrame = true;

			handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));

			Assert.Null(((IElementHandler)handler).PlatformView);
			Assert.Null(handler.ContainerView);
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GradientCornerRadiusUpdatesWhenResized(bool autoresize)
		{
			var button = new ButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				Width = 50,
				Height = 50,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			var radii = await InvokeOnMainThreadAsync(() =>
			{
				var cornerRadiusMapCount = 0;
				var mapper = new PropertyMapper<IButton, IButtonHandler>(ButtonHandler.Mapper);
				mapper.AppendToMapping(nameof(IButtonStroke.CornerRadius), (_, _) => cornerRadiusMapCount++);
				var handler = new ButtonHandler(mapper);
				InitializeViewHandler(button, handler);

				double GetGradientCornerRadius()
				{
					var backgroundLayer = handler.PlatformView.Layer.Sublayers?.FirstOrDefault(layer => layer.Name == "MauiBackgroundLayer");
					Assert.NotNull(backgroundLayer);
					return backgroundLayer.CornerRadius;
				}

				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				var initialRadius = GetGradientCornerRadius();

				var resizedBounds = new Microsoft.Maui.Graphics.Rect(0, 0, 40, 40);
				handler.PlatformArrange(resizedBounds);
				var resizedRadius = GetGradientCornerRadius();

				var mapCountAfterResize = cornerRadiusMapCount;
				handler.PlatformArrange(resizedBounds);
				var sameSizeRadius = GetGradientCornerRadius();
				Assert.Equal(mapCountAfterResize, cornerRadiusMapCount);

				var wrapper = Assert.IsAssignableFrom<WrapperView>(handler.ContainerView);
				wrapper.SetNeedsLayout();
				wrapper.LayoutIfNeeded();
				Assert.Equal(mapCountAfterResize, cornerRadiusMapCount);

				if (autoresize)
				{
					wrapper.AutosizesSubviews = true;
					handler.PlatformView.AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
				}

				wrapper.Bounds = new CGRect(0, 0, 100, 100);
				if (autoresize && handler.PlatformView.Bounds.Size != wrapper.Bounds.Size)
				{
					// Model an already-resized child even if UIKit defers autoresizing until layout.
					handler.PlatformView.Frame = wrapper.Bounds;
				}

				wrapper.SetNeedsLayout();
				wrapper.LayoutIfNeeded();
				Assert.Equal(mapCountAfterResize + 1, cornerRadiusMapCount);

				wrapper.SetNeedsLayout();
				wrapper.LayoutIfNeeded();
				Assert.Equal(mapCountAfterResize + 1, cornerRadiusMapCount);

				return (initialRadius, resizedRadius, sameSizeRadius,
					nativeRadius: (double)handler.PlatformView.Layer.CornerRadius, nativeGradientRadius: GetGradientCornerRadius());
			});

			Assert.Equal(25, radii.initialRadius, Precision);
			Assert.Equal(20, radii.resizedRadius, Precision);
			Assert.Equal(20, radii.sameSizeRadius, Precision);
			Assert.Equal(50, radii.nativeRadius, Precision);
			Assert.Equal(50, radii.nativeGradientRadius, Precision);
		}

		[Fact]
		public Task CornerRadiusUpdatesWhenFrameCommandPresizesPlatformView() => InvokeOnMainThreadAsync(() =>
		{
			var button = new ButtonStub
			{
				Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
				CornerRadius = 100,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			var commandMapper = new CommandMapper<IButton, IButtonHandler>(ButtonHandler.CommandMapper);
			commandMapper.AppendToMapping(nameof(IView.Frame), (handler, _, _) =>
			{
				// Synchronize the native button to the wrapper before WrapperView lays it out.
				if (handler is IPlatformViewHandler { ContainerView: { } container } platformHandler)
					platformHandler.PlatformView!.Frame = container.Bounds;
			});
			var handler = new ButtonHandler(null, commandMapper);
			InitializeViewHandler(button, handler);

			handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
			handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 100, 100));

			var backgroundLayer = handler.PlatformView.Layer.Sublayers?.FirstOrDefault(layer => layer.Name == "MauiBackgroundLayer");
			Assert.NotNull(backgroundLayer);
			Assert.Equal(50, (double)handler.PlatformView.Layer.CornerRadius, Precision);
			Assert.Equal(50, (double)backgroundLayer.CornerRadius, Precision);
		});

		[Fact]
		public async Task CornerRadiusUpdatesWhenResized()
		{
			var button = new ButtonStub
			{
				CornerRadius = 100,
				Width = 50,
				Height = 50,
				DesiredSize = new Microsoft.Maui.Graphics.Size(50, 50)
			};

			var radii = await GetValueAsync(button, handler =>
			{
				handler.PlatformArrange(new Microsoft.Maui.Graphics.Rect(0, 0, 50, 50));
				var initialRadius = (double)handler.PlatformView.Layer.CornerRadius;

				var resizedBounds = new Microsoft.Maui.Graphics.Rect(0, 0, 40, 40);
				handler.PlatformArrange(resizedBounds);
				var resizedRadius = (double)handler.PlatformView.Layer.CornerRadius;
				handler.PlatformArrange(resizedBounds);

				return (initialRadius, resizedRadius, sameSizeRadius: (double)handler.PlatformView.Layer.CornerRadius);
			});

			Assert.Equal(25, radii.initialRadius, Precision);
			Assert.Equal(20, radii.resizedRadius, Precision);
			Assert.Equal(20, radii.sameSizeRadius, Precision);
		}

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
					double previousWidth = handler.PlatformView.Bounds.Width;

					button.CharacterSpacing = newCharacterSpacing;
					handler.UpdateValue(nameof(ILabel.CharacterSpacing));

					var platformCharacterSpacing = GetNativeCharacterSpacing(handler);
					Assert.Equal(newCharacterSpacing, platformCharacterSpacing);

					handler.PlatformView.SizeToFit();
					double newWidth = handler.PlatformView.Bounds.Width;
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

#pragma warning disable CA1416, CA1422
		UIEdgeInsets GetNativePadding(ButtonHandler buttonHandler) =>
			GetNativeButton(buttonHandler).ContentEdgeInsets;
#pragma warning restore CA1416, CA1422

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

		UILineBreakMode GetNativeLineBreakMode(ButtonHandler buttonHandler) =>
			GetNativeButton(buttonHandler).TitleLabel.LineBreakMode;
	}
}