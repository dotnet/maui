#nullable enable
using System;
using System.ComponentModel;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DeviceTests.ImageAnalysis;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ButtonTests
	{
		[Fact]
		public async Task ImageAlignmentStopsAfterMapperDisconnectsHandler()
		{
			var button = new Button
			{
				Text = "Title",
				HorizontalTextAlignment = TextAlignment.Start,
				VerticalTextAlignment = TextAlignment.Start
			};
			var handler = await CreateHandlerAsync<DisconnectingImageAlignmentHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				using var image = UIImage.FromBundle("red.png");
				Assert.NotNull(image);
				handler.ImageSourceLoader.Setter.SetImageSource(image);

				Assert.Null(((IElementHandler)handler).VirtualView);
			});
		}

		class DisconnectingImageAlignmentHandler : ButtonHandler
		{
			public DisconnectingImageAlignmentHandler() : base(CreateMapper())
			{
			}

			static IPropertyMapper CreateMapper()
			{
				var mapper = new PropertyMapper<IButton, IButtonHandler>(ButtonHandler.Mapper);
				mapper.AppendToMapping(nameof(Button.HorizontalTextAlignment), (handler, button) =>
				{
					if (handler.PlatformView.CurrentImage is not null)
						handler.DisconnectHandler();
				});
				return mapper;
			}
		}

		[Fact]
		public async Task AlignmentMapperCustomizationSurvivesArrange()
		{
			var button = new Button
			{
				Text = "Customized title",
				HorizontalTextAlignment = TextAlignment.Start,
				VerticalTextAlignment = TextAlignment.Start
			};
			var handler = await CreateHandlerAsync<CustomizedAlignmentButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				((ICrossPlatformLayout)button).CrossPlatformArrange(new Rect(0, 0, 300, 100));
				Assert.Equal(UITextAlignment.Right, handler.PlatformView.TitleLabel.TextAlignment);
				button.VerticalTextAlignment = TextAlignment.End;
				Assert.Equal(UITextAlignment.Right, handler.PlatformView.TitleLabel.TextAlignment);
			});
		}

		class CustomizedAlignmentButtonHandler : ButtonHandler
		{
			public CustomizedAlignmentButtonHandler() : base(CreateMapper())
			{
			}

			static IPropertyMapper CreateMapper()
			{
				var mapper = new PropertyMapper<Button, IButtonHandler>(ButtonHandler.Mapper);
				mapper.AppendToMapping(nameof(Button.HorizontalTextAlignment), (handler, button) =>
					handler.PlatformView.TitleLabel.TextAlignment = UITextAlignment.Right);
				return mapper;
			}
		}

		class ConfiguredAlignmentButtonHandler : ButtonHandler
		{
			public ConfiguredAlignmentButtonHandler()
			{
			}

			protected ConfiguredAlignmentButtonHandler(IPropertyMapper mapper) : base(mapper)
			{
			}

			protected override UIButton CreatePlatformView()
			{
				var button = base.CreatePlatformView();
				var configuration = UIButtonConfiguration.BorderedButtonConfiguration;
				configuration.ImagePlacement = NSDirectionalRectEdge.Trailing;
				configuration.ImagePadding = 24;
				button.Configuration = configuration;
				return button;
			}
		}

		class CustomizedConfiguredContentLayoutHandler : ConfiguredAlignmentButtonHandler
		{
			public CustomizedConfiguredContentLayoutHandler() : base(CreateMapper())
			{
			}

			static IPropertyMapper CreateMapper()
			{
				var mapper = new PropertyMapper<Button, IButtonHandler>(ButtonHandler.Mapper);
				mapper.AppendToMapping(nameof(Button.ContentLayout), (handler, button) =>
				{
					if (handler.PlatformView.Configuration is { } config)
					{
						config.ImagePadding = 32;
						handler.PlatformView.Configuration = config;
					}
				});
				return mapper;
			}
		}

		class CustomizedConfiguredPaddingHandler : ConfiguredAlignmentButtonHandler
		{
			public CustomizedConfiguredPaddingHandler() : base(CreateMapper())
			{
			}

			static IPropertyMapper CreateMapper()
			{
				var mapper = new PropertyMapper<Button, IButtonHandler>(ButtonHandler.Mapper);
				mapper.AppendToMapping(nameof(Button.Padding), (handler, button) =>
				{
					if (handler.PlatformView.Configuration is { } config)
					{
						config.ContentInsets = new NSDirectionalEdgeInsets(64, 64, 64, 64);
						handler.PlatformView.Configuration = config;
					}
				});
				return mapper;
			}
		}

		class LegacyImageGroupButtonHandler : ButtonHandler
		{
			public LegacyImageGroupButtonHandler() : this(new PropertyMapper<Button, IButtonHandler>(ButtonHandler.Mapper))
			{
			}

			protected LegacyImageGroupButtonHandler(PropertyMapper<Button, IButtonHandler> mapper) : base(mapper)
			{
				// Catalyst's stock background and text color mappings can install a configuration.
				mapper[nameof(Button.Background)] = (handler, button) =>
					handler.PlatformView.UpdateBackground(((IView)button).Background);
				mapper[nameof(Button.TextColor)] = (handler, button) =>
					handler.PlatformView.UpdateTextColor(button);
			}

			protected override UIButton CreatePlatformView() => new(UIButtonType.System);
		}

		public enum ImageGroupHorizontalOverride { Control, Title, Both }

		class ImageGroupCustomizedAlignmentButtonHandler : LegacyImageGroupButtonHandler
		{
			public ImageGroupCustomizedAlignmentButtonHandler() : this(ImageGroupHorizontalOverride.Both)
			{
			}

			protected ImageGroupCustomizedAlignmentButtonHandler(ImageGroupHorizontalOverride horizontalOverride) : base(CreateMapper(horizontalOverride))
			{
			}

			static PropertyMapper<Button, IButtonHandler> CreateMapper(ImageGroupHorizontalOverride horizontalOverride)
			{
				var mapper = new PropertyMapper<Button, IButtonHandler>(ButtonHandler.Mapper);
				mapper.AppendToMapping(nameof(Button.HorizontalTextAlignment), (handler, button) =>
				{
					if (horizontalOverride is not ImageGroupHorizontalOverride.Title)
						handler.PlatformView.HorizontalAlignment = UIControlContentHorizontalAlignment.Center;
					if (horizontalOverride is not ImageGroupHorizontalOverride.Control &&
						button.HorizontalTextAlignment == TextAlignment.Justify)
						handler.PlatformView.TitleLabel.TextAlignment = UITextAlignment.Left;
				});
				mapper.AppendToMapping(nameof(Button.VerticalTextAlignment), (handler, button) =>
					handler.PlatformView.VerticalAlignment = UIControlContentVerticalAlignment.Center);
				return mapper;
			}
		}

		class ImageGroupCustomizedTitleAlignmentButtonHandler : ImageGroupCustomizedAlignmentButtonHandler
		{
			public ImageGroupCustomizedTitleAlignmentButtonHandler() : base(ImageGroupHorizontalOverride.Title)
			{
			}
		}

		class ImageGroupCustomizedControlAlignmentButtonHandler : ImageGroupCustomizedAlignmentButtonHandler
		{
			public ImageGroupCustomizedControlAlignmentButtonHandler() : base(ImageGroupHorizontalOverride.Control)
			{
			}
		}

		class InheritedTextAlignmentButtonHandler : ButtonHandler
		{
			public InheritedTextAlignmentButtonHandler() : base(CreateMapper())
			{
			}

			static IPropertyMapper CreateMapper()
			{
				var parent = new PropertyMapper<ITextButton, IButtonHandler>
				{
					[nameof(Button.HorizontalTextAlignment)] = (handler, _) =>
						handler.PlatformView.HorizontalAlignment = UIControlContentHorizontalAlignment.Leading,
					[nameof(Button.VerticalTextAlignment)] = (handler, _) =>
						handler.PlatformView.VerticalAlignment = UIControlContentVerticalAlignment.Top
				};
				var mapper = new PropertyMapper<IButton, IButtonHandler>(parent, ButtonHandler.Mapper);
				Button.RemapTextAlignment(mapper);
				return mapper;
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TextUpdateDoesNotReplayInheritedUnsetAlignment(bool clearAlignmentFirst)
		{
			var button = new Button { Text = "Initial title" };
			var handler = await CreateHandlerAsync<InheritedTextAlignmentButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var platform = handler.PlatformView;
				Assert.Equal(UIControlContentHorizontalAlignment.Leading, platform.HorizontalAlignment);
				Assert.Equal(UIControlContentVerticalAlignment.Top, platform.VerticalAlignment);

				if (clearAlignmentFirst)
				{
					button.HorizontalTextAlignment = TextAlignment.Center;
					button.VerticalTextAlignment = TextAlignment.Center;
					button.ClearValue(Button.HorizontalTextAlignmentProperty);
					button.ClearValue(Button.VerticalTextAlignmentProperty);
				}

				platform.HorizontalAlignment = UIControlContentHorizontalAlignment.Trailing;
				platform.VerticalAlignment = UIControlContentVerticalAlignment.Bottom;
				button.Text = "Updated title";
				Assert.Equal("Updated title", platform.CurrentTitle);
				Assert.Equal(UIControlContentHorizontalAlignment.Trailing, platform.HorizontalAlignment);
				Assert.Equal(UIControlContentVerticalAlignment.Bottom, platform.VerticalAlignment);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ImageUpdateDoesNotReplayInheritedUnsetAlignment(bool clearAlignmentFirst)
		{
			var button = new Button { Text = "Initial title", ImageSource = "red.png" };
			var handler = await CreateHandlerAsync<InheritedTextAlignmentButtonHandler>(button);
			await InvokeOnMainThreadAsync(async () =>
			{
				var platform = handler.PlatformView;
				await AssertHelpers.AssertEventually(() => platform.CurrentImage is not null);
				if (clearAlignmentFirst)
				{
					button.HorizontalTextAlignment = TextAlignment.Center;
					button.VerticalTextAlignment = TextAlignment.Center;
					button.ClearValue(Button.HorizontalTextAlignmentProperty);
					button.ClearValue(Button.VerticalTextAlignmentProperty);
				}

				platform.HorizontalAlignment = UIControlContentHorizontalAlignment.Trailing;
				platform.VerticalAlignment = UIControlContentVerticalAlignment.Bottom;
				button.ImageSource = null;
				await AssertHelpers.AssertEventually(() => platform.CurrentImage is null);
				Assert.Equal(UIControlContentHorizontalAlignment.Trailing, platform.HorizontalAlignment);
				Assert.Equal(UIControlContentVerticalAlignment.Bottom, platform.VerticalAlignment);

				button.ImageSource = "red.png";
				await AssertHelpers.AssertEventually(() => platform.CurrentImage is not null);
				Assert.Equal(UIControlContentHorizontalAlignment.Trailing, platform.HorizontalAlignment);
				Assert.Equal(UIControlContentVerticalAlignment.Bottom, platform.VerticalAlignment);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task FlowDirectionDoesNotReplayInheritedUnsetAlignment(bool clearAlignmentFirst)
		{
			var button = new Button { Text = "Title", FlowDirection = FlowDirection.LeftToRight };
			var handler = await CreateHandlerAsync<InheritedTextAlignmentButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var platform = handler.PlatformView;
				Assert.Equal(UISemanticContentAttribute.ForceLeftToRight, platform.SemanticContentAttribute);
				Assert.Equal(UIControlContentHorizontalAlignment.Leading, platform.HorizontalAlignment);
				if (clearAlignmentFirst)
				{
					button.HorizontalTextAlignment = TextAlignment.Center;
					button.ClearValue(Button.HorizontalTextAlignmentProperty);
				}

				platform.HorizontalAlignment = UIControlContentHorizontalAlignment.Right;
				platform.TitleLabel.TextAlignment = UITextAlignment.Right;
				button.FlowDirection = FlowDirection.RightToLeft;
				Assert.Equal(UISemanticContentAttribute.ForceRightToLeft, platform.SemanticContentAttribute);
				Assert.Equal(UIControlContentHorizontalAlignment.Right, platform.HorizontalAlignment);
				Assert.Equal(UITextAlignment.Right, platform.TitleLabel.TextAlignment);
			});
		}

		[Fact]
		public async Task FlowDirectionRefreshesExplicitHorizontalAlignment()
		{
			var button = new Button
			{
				Text = "Title",
				FlowDirection = FlowDirection.LeftToRight,
				HorizontalTextAlignment = TextAlignment.Start
			};
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var platform = handler.PlatformView;
				Assert.Equal(UITextAlignment.Left, platform.TitleLabel.TextAlignment);
				button.FlowDirection = FlowDirection.RightToLeft;
				Assert.Equal(UIControlContentHorizontalAlignment.Leading, platform.HorizontalAlignment);
				Assert.Equal(UITextAlignment.Right, platform.TitleLabel.TextAlignment);
			});
		}

#if IOS && !MACCATALYST
		[Fact]
		public async Task NativeAlignmentIsNotRewrittenWhenUnset()
		{
			var button = new Button { Text = "Initial title" };
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var platform = handler.PlatformView;
				platform.HorizontalAlignment = UIControlContentHorizontalAlignment.Trailing;
				platform.VerticalAlignment = UIControlContentVerticalAlignment.Bottom;
				platform.TitleLabel.TextAlignment = UITextAlignment.Right;
				button.Text = "Updated title";
				Assert.Equal(UIControlContentHorizontalAlignment.Trailing, platform.HorizontalAlignment);
				Assert.Equal(UIControlContentVerticalAlignment.Bottom, platform.VerticalAlignment);
				Assert.Equal(UITextAlignment.Right, platform.TitleLabel.TextAlignment);
			});
		}

		[Theory]
		[InlineData(TextAlignment.Start)]
		[InlineData(TextAlignment.Center)]
		[InlineData(TextAlignment.End)]
		[InlineData(TextAlignment.Justify)]
		public async Task NativeTextAlignmentCanBeChangedAndCleared(TextAlignment alignment)
		{
			var button = new Button { Text = "First line\nSecond line", FlowDirection = FlowDirection.LeftToRight };
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var platform = handler.PlatformView;
				platform.HorizontalAlignment = UIControlContentHorizontalAlignment.Leading;
				platform.VerticalAlignment = UIControlContentVerticalAlignment.Top;
				platform.TitleLabel.TextAlignment = UITextAlignment.Left;
				var originalHorizontal = platform.HorizontalAlignment;
				var originalVertical = platform.VerticalAlignment;
				var originalTitle = platform.TitleLabel.TextAlignment;
				var horizontal = alignment switch
				{
					TextAlignment.Justify => UIControlContentHorizontalAlignment.Fill,
					TextAlignment.Start => UIControlContentHorizontalAlignment.Leading,
					TextAlignment.End => UIControlContentHorizontalAlignment.Trailing,
					_ => UIControlContentHorizontalAlignment.Center
				};
				var vertical = alignment switch
				{
					TextAlignment.Start => UIControlContentVerticalAlignment.Top,
					TextAlignment.End => UIControlContentVerticalAlignment.Bottom,
					_ => UIControlContentVerticalAlignment.Center
				};

				button.HorizontalTextAlignment = alignment;
				Assert.Equal(horizontal, platform.HorizontalAlignment);
				Assert.Equal(originalVertical, platform.VerticalAlignment);
				Assert.Equal(alignment switch
				{
					TextAlignment.Justify => UITextAlignment.Justified,
					TextAlignment.Start => UITextAlignment.Left,
					TextAlignment.End => UITextAlignment.Right,
					_ => UITextAlignment.Center
				}, platform.TitleLabel.TextAlignment);
				button.VerticalTextAlignment = alignment == TextAlignment.Justify ? TextAlignment.Center : alignment;
				Assert.Equal(vertical, platform.VerticalAlignment);
				button.ClearValue(Button.HorizontalTextAlignmentProperty);
				Assert.Equal(originalHorizontal, platform.HorizontalAlignment);
				Assert.Equal(originalTitle, platform.TitleLabel.TextAlignment);
				Assert.Equal(vertical, platform.VerticalAlignment);

				button.Text = string.Empty;
				Assert.Equal(originalVertical, platform.VerticalAlignment);
				button.Text = "Restored title";
				Assert.Equal(vertical, platform.VerticalAlignment);
				button.ClearValue(Button.VerticalTextAlignmentProperty);
				Assert.Equal(originalVertical, platform.VerticalAlignment);
			});
		}

#endif
		[Fact]
		public async Task DisconnectRestoresOwnedNativeAlignment()
		{
			var button = new Button { Text = "Title", FlowDirection = FlowDirection.LeftToRight };
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var platform = handler.PlatformView;
				var originalHorizontal = platform.HorizontalAlignment;
				var originalVertical = platform.VerticalAlignment;
				var originalTitle = platform.TitleLabel.TextAlignment;
				button.HorizontalTextAlignment = TextAlignment.End;
				button.VerticalTextAlignment = TextAlignment.End;
				Assert.Equal(UIControlContentVerticalAlignment.Bottom, platform.VerticalAlignment);

				((IElementHandler)handler).DisconnectHandler();
				Assert.Equal(originalHorizontal, platform.HorizontalAlignment);
				Assert.Equal(originalVertical, platform.VerticalAlignment);
				Assert.Equal(originalTitle, platform.TitleLabel.TextAlignment);
			});
		}

		[Fact]
		public async Task RebindingToNonControlsButtonRestoresOwnedNativeAlignment()
		{
			var button = new Button { Text = "Title" };
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var platform = handler.PlatformView;
				var originalHorizontal = platform.HorizontalAlignment;
				var originalVertical = platform.VerticalAlignment;
				var originalTitle = platform.TitleLabel.TextAlignment;
				button.HorizontalTextAlignment = TextAlignment.End;
				button.VerticalTextAlignment = TextAlignment.End;
				Assert.True(handler.OwnsHorizontalTextAlignment);
				Assert.True(handler.OwnsVerticalTextAlignment);

				handler.SetVirtualView(new NonControlsButton());
				Assert.Same(platform, handler.PlatformView);
				Assert.False(handler.OwnsHorizontalTextAlignment);
				Assert.False(handler.OwnsVerticalTextAlignment);
				Assert.Equal(originalHorizontal, platform.HorizontalAlignment);
				Assert.Equal(originalVertical, platform.VerticalAlignment);
				Assert.Equal(originalTitle, platform.TitleLabel.TextAlignment);
			});
		}

		class NonControlsButton : Microsoft.Maui.Controls.View, ITextButton
		{
			public Thickness Padding => Thickness.Zero;
			public Color StrokeColor => Colors.Black;
			public double StrokeThickness => 0;
			public CornerRadius CornerRadius => 0;
			public string Text => "Rebound";
			public Color TextColor => Colors.Black;
			public double CharacterSpacing => 0;
			public Font Font => Font.Default;
			public void Clicked() { }
			public void Pressed() { }
			public void Released() { }
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task ReleasingLegacyImageAndTitleAlignmentRestoresOwnedInsets(bool customizeTitleInsets, bool rebind)
		{
			var button = new Button
			{
				Text = "Title",
				ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Top, 10)
			};
			var handler = await CreateHandlerAsync<LegacyImageGroupButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var platform = handler.PlatformView;
				Assert.Null(platform.Configuration);
				using var image = UIImage.FromBundle("red.png");
				Assert.NotNull(image);
				handler.ImageSourceLoader.Setter.SetImageSource(image);

				var bounds = new Rect(0, 0, 300, 180);
				var layout = (ICrossPlatformLayout)button;
				layout.CrossPlatformArrange(bounds);
#pragma warning disable CA1416, CA1422
				var imageInsets = platform.ImageEdgeInsets;
				var titleInsets = platform.TitleEdgeInsets;
				button.VerticalTextAlignment = TextAlignment.Start;
				layout.CrossPlatformArrange(bounds);
				Assert.NotEqual(imageInsets, platform.ImageEdgeInsets);
				Assert.NotEqual(titleInsets, platform.TitleEdgeInsets);
				if (customizeTitleInsets)
				{
					titleInsets = new UIEdgeInsets(4, 8, 12, 16);
					platform.TitleEdgeInsets = titleInsets;
				}

				if (rebind)
				{
					handler.SetVirtualView(new NonControlsButton());
					Assert.Same(platform, handler.PlatformView);
				}
				else
				{
					((IElementHandler)handler).DisconnectHandler();
				}

				Assert.Equal(imageInsets, platform.ImageEdgeInsets);
				Assert.Equal(titleInsets, platform.TitleEdgeInsets);
#pragma warning restore CA1416, CA1422
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ConfiguredImagePreservesNativeDefaultsWithoutExplicitTextAlignment(bool explicitContentLayout)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<Button, ConfiguredAlignmentButtonHandler>()));
			var button = new Button { Text = "Native title", ImageSource = "red.png", Padding = new Thickness(40) };
			if (explicitContentLayout)
				button.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 10);
			await CreateHandlerAndAddToWindow(button, async () =>
			{
				var platform = ((ButtonHandler)button.Handler!).PlatformView;
				await AssertHelpers.AssertEventually(() => platform.CurrentImage is not null && platform.Bounds.Width > 0);
				var bounds = new Rect(0, 0, platform.Bounds.Width, platform.Bounds.Height);
				var layout = (ICrossPlatformLayout)button;
				layout.CrossPlatformArrange(bounds);
				var nativeInsets = platform.Configuration!.ContentInsets;
				Assert.Equal(NSDirectionalRectEdge.Trailing, platform.Configuration.ImagePlacement);
				Assert.Equal(24d, (double)platform.Configuration.ImagePadding);

				button.HorizontalTextAlignment = TextAlignment.Start;
				layout.CrossPlatformArrange(bounds);
				Assert.Equal(new NSDirectionalEdgeInsets(nativeInsets.Top, 40, nativeInsets.Bottom, 40),
					platform.Configuration.ContentInsets);
				Assert.Equal(explicitContentLayout ? NSDirectionalRectEdge.Leading : NSDirectionalRectEdge.Trailing, platform.Configuration.ImagePlacement);
				Assert.Equal(explicitContentLayout ? 10d : 24d, (double)platform.Configuration.ImagePadding);

				button.ClearValue(Button.HorizontalTextAlignmentProperty);
				layout.CrossPlatformArrange(bounds);
				Assert.Equal(nativeInsets, platform.Configuration.ContentInsets);
				Assert.Equal(NSDirectionalRectEdge.Trailing, platform.Configuration.ImagePlacement);
				Assert.Equal(24d, (double)platform.Configuration.ImagePadding);
			});
		}

		[Fact]
		public async Task EqualContentLayoutSetAndClearRefreshesConfiguredImageLayout()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<Button, ConfiguredAlignmentButtonHandler>()));
			var button = new Button { Text = "Title", ImageSource = "red.png", HorizontalTextAlignment = TextAlignment.Start };
			button.ContentLayout = button.ContentLayout;

			await CreateHandlerAndAddToWindow(button, async () =>
			{
				var platform = ((ButtonHandler)button.Handler!).PlatformView;
				await AssertHelpers.AssertEventually(() => platform.CurrentImage is not null && platform.Bounds.Width > 0);
				((ICrossPlatformLayout)button).CrossPlatformArrange(new Rect(0, 0, platform.Bounds.Width, platform.Bounds.Height));
				Assert.Equal(NSDirectionalRectEdge.Leading, platform.Configuration!.ImagePlacement);
				Assert.Equal(10d, (double)platform.Configuration.ImagePadding);

				button.ClearValue(Button.ContentLayoutProperty);
				Assert.Equal(NSDirectionalRectEdge.Trailing, platform.Configuration.ImagePlacement);
				Assert.Equal(24d, (double)platform.Configuration.ImagePadding);

				button.ContentLayout = button.ContentLayout;
				Assert.Equal(NSDirectionalRectEdge.Leading, platform.Configuration.ImagePlacement);
				Assert.Equal(10d, (double)platform.Configuration.ImagePadding);
			});
		}

		[Fact]
		public async Task ConfiguredContentLayoutMapperCustomizationSurvivesArrange()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<Button, CustomizedConfiguredContentLayoutHandler>()));
			var button = new Button
			{
				Text = "Title",
				ImageSource = "red.png",
				ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 10),
				HorizontalTextAlignment = TextAlignment.Start
			};
			await CreateHandlerAndAddToWindow(button, async () =>
			{
				var platform = ((ButtonHandler)button.Handler!).PlatformView;
				await AssertHelpers.AssertEventually(() => platform.CurrentImage is not null && platform.Bounds.Width > 0);
				var bounds = new Rect(0, 0, platform.Bounds.Width, platform.Bounds.Height);
				((ICrossPlatformLayout)button).CrossPlatformArrange(bounds);
				Assert.Equal(NSDirectionalRectEdge.Leading, platform.Configuration!.ImagePlacement);
				Assert.Equal(32d, (double)platform.Configuration.ImagePadding);

				button.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Top, 12);
				((ICrossPlatformLayout)button).CrossPlatformArrange(bounds);
				Assert.Equal(NSDirectionalRectEdge.Top, platform.Configuration.ImagePlacement);
				Assert.Equal(32d, (double)platform.Configuration.ImagePadding);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ConfiguredPaddingMapperCustomizationSurvivesArrange(bool explicitAlignment)
		{
			var button = new Button
			{
				Text = "Title",
				Padding = new Thickness(40),
				BorderWidth = 0
			};
			if (explicitAlignment)
				button.HorizontalTextAlignment = TextAlignment.Start;
			var handler = await CreateHandlerAsync<CustomizedConfiguredPaddingHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var layout = (ICrossPlatformLayout)button;
				var bounds = new Rect(0, 0, 300, 180);
				var customInsets = new NSDirectionalEdgeInsets(64, 64, 64, 64);
				Assert.Equal(customInsets, handler.PlatformView.Configuration!.ContentInsets);
				var configuration = handler.PlatformView.Configuration;
				var nativeInsets = new NSDirectionalEdgeInsets(1, 2, 3, 4);
				configuration.ContentInsets = nativeInsets;
				handler.PlatformView.Configuration = configuration;
				layout.CrossPlatformArrange(bounds);
				Assert.Equal(explicitAlignment ? customInsets : nativeInsets, handler.PlatformView.Configuration.ContentInsets);

				if (explicitAlignment)
				{
					configuration = handler.PlatformView.Configuration;
					configuration.ContentInsets = nativeInsets;
					handler.PlatformView.Configuration = configuration;
					layout.CrossPlatformArrange(bounds);
					Assert.Equal(customInsets, handler.PlatformView.Configuration.ContentInsets);
				}

				button.Padding = new Thickness(20);
				layout.CrossPlatformArrange(bounds);
				Assert.Equal(customInsets, handler.PlatformView.Configuration.ContentInsets);
			});
		}

		[Fact]
		public async Task ConfiguredTitlePaddingSurvivesImageRemoval()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<Button, ConfiguredAlignmentButtonHandler>()));
			var button = new Button { Text = "Title", Padding = new Thickness(40), BorderWidth = 2 };
			await CreateHandlerAndAddToWindow(button, async () =>
			{
				var platform = ((ButtonHandler)button.Handler!).PlatformView;
				await AssertHelpers.AssertEventually(() => platform.Bounds.Width > 0);
				var bounds = new Rect(0, 0, platform.Bounds.Width, platform.Bounds.Height);
				var layout = (ICrossPlatformLayout)button;
				layout.CrossPlatformArrange(bounds);
				var nativeInsets = platform.Configuration!.ContentInsets;
				var alignedInsets = new NSDirectionalEdgeInsets(42, nativeInsets.Leading, 42, nativeInsets.Trailing);
				Assert.NotEqual(alignedInsets, nativeInsets);

				button.VerticalTextAlignment = TextAlignment.Start;
				layout.CrossPlatformArrange(bounds);
				Assert.Equal(alignedInsets, platform.Configuration.ContentInsets);

				button.ImageSource = "red.png";
				await AssertHelpers.AssertEventually(() => platform.CurrentImage is not null);
				layout.CrossPlatformArrange(bounds);
				Assert.Equal(alignedInsets, platform.Configuration.ContentInsets);

				button.Text = null;
				layout.CrossPlatformArrange(bounds);
				Assert.Equal(nativeInsets, platform.Configuration.ContentInsets);

				button.Text = "Title";
				button.ImageSource = null;
				await AssertHelpers.AssertEventually(() => platform.CurrentImage is null);
				layout.CrossPlatformArrange(bounds);
				Assert.Equal(alignedInsets, platform.Configuration.ContentInsets);

				button.ClearValue(Button.VerticalTextAlignmentProperty);
				layout.CrossPlatformArrange(bounds);
				Assert.Equal(nativeInsets, platform.Configuration.ContentInsets);
			});
		}

		[Fact]
		public async Task BitmapButtonPreservesTemplateImageWhenMeasuredBeforeNativeLayout()
		{
			var button = new Button { Padding = 0 };
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var nativeButton = GetPlatformButton(handler);
				using var renderer = new UIGraphicsImageRenderer(new CGSize(100, 50));
				using var image = renderer.CreateImage(context => context.CGContext.FillRect(new CGRect(0, 0, 100, 50)));
				using var original = image.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
				using var template = image.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);
				nativeButton.Frame = new CGRect(0, 0, 120, 70);
				nativeButton.SetImage(original, UIControlState.Normal);
				nativeButton.LayoutIfNeeded();
				Assert.Equal(UIImageRenderingMode.AlwaysOriginal, nativeButton.ImageView.Image?.RenderingMode);

				nativeButton.SetImage(template, UIControlState.Normal);
				((ICrossPlatformLayout)button).CrossPlatformMeasure(60, 60);

				var resized = nativeButton.ImageView.Image;
				Assert.NotNull(resized);
				Assert.InRange((double)resized.Size.Width, 59.9, 60.1);
				Assert.Equal(UIImageRenderingMode.AlwaysTemplate, resized.RenderingMode);
			});
		}

		[Fact]
		public async Task FontImageFitsActualArrangeSizeAfterMeasuringBelowMinimum()
		{
			var button = new Button
			{
				ImageSource = new FontImageSource { Glyph = "M", Size = 40, FontAutoScalingEnabled = false },
				MinimumWidthRequest = 44,
				MinimumHeightRequest = 44,
				Padding = 0,
				BorderWidth = 0
			};
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(async () =>
			{
				var nativeButton = GetPlatformButton(handler);
				Assert.NotNull(nativeButton.Configuration);
				await AssertEventually(() => nativeButton.ImageForState(UIControlState.Normal) is not null);
				var originalSize = nativeButton.ImageForState(UIControlState.Normal)!.Size;
				var originalExtent = Math.Max(originalSize.Width, originalSize.Height);
				Assert.True(originalExtent > 33, "The font image must be noticeably larger than the measure constraint.");

				var container = handler.ContainerView;
				Assert.NotNull(container);

				AssertImageAfterArrange(44);
				AssertImageAfterArrange(32);
				AssertImageAfterArrange(44);

				void AssertImageAfterArrange(int arrangeSize)
				{
					Assert.Equal(new Size(44, 44), button.Measure(32, 32));
					button.Arrange(new Rect(0, 0, arrangeSize, arrangeSize));
					container.LayoutIfNeeded();
					nativeButton.LayoutIfNeeded();

					Assert.Equal(new CGSize(arrangeSize, arrangeSize), nativeButton.Bounds.Size);
					var displayedImage = nativeButton.ImageView?.Image;
					Assert.NotNull(displayedImage);
					var expectedExtent = Math.Min(originalExtent, arrangeSize);
					var displayedExtent = Math.Max(displayedImage.Size.Width, displayedImage.Size.Height);
					Assert.InRange(displayedExtent, expectedExtent - 0.5, expectedExtent + 0.5);
				}
			});
		}

		[Fact]
		public async Task ButtonDoesNotDrawAnImageWhenArrangedAtZeroSize()
		{
			var button = new Button { Padding = 0 };
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				const int hostSize = 160;
				var nativeButton = GetPlatformButton(handler);
				nativeButton.ClipsToBounds = false;
				var layout = (ICrossPlatformLayout)button;
				using var host = new UIView(new CGRect(0, 0, hostSize, hostSize)) { BackgroundColor = UIColor.White };
				using var renderer = new UIGraphicsImageRenderer(new CGSize(40, 40));
				using var image = renderer.CreateImage(context =>
				{
					context.CGContext.SetFillColor(UIColor.Red.CGColor);
					context.CGContext.FillRect(new CGRect(0, 0, 40, 40));
				});
				using var original = image.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
				nativeButton.SetImage(original, UIControlState.Normal);
				host.AddSubview(nativeButton);

				var visibleFrame = new CGRect(40, 40, 80, 80);
				Arrange(visibleFrame);
				Assert.True(ContainsRed());

				foreach (var collapsedFrame in new[] { new CGRect(80, 80, 0, 0), new CGRect(80, 40, 0, 80), new CGRect(40, 80, 80, 0) })
				{
					Arrange(collapsedFrame);
					Assert.True(nativeButton.ClipsToBounds);
					Assert.False(ContainsRed(), $"The image is visible at {collapsedFrame}.");

					Arrange(visibleFrame);
					Assert.False(nativeButton.ClipsToBounds);
					Assert.True(ContainsRed());
				}

				bool ContainsRed()
				{
					const int bytesPerPixel = 4;
					var pixels = new byte[hostSize * hostSize * bytesPerPixel];
					using var colorSpace = CGColorSpace.CreateDeviceRGB();
					using var context = new CGBitmapContext(pixels, hostSize, hostSize, 8, hostSize * bytesPerPixel,
						colorSpace, CGBitmapFlags.ByteOrder32Big | CGBitmapFlags.PremultipliedLast);
					host.Layer.RenderInContext(context);

					for (int i = 0; i < pixels.Length; i += bytesPerPixel)
					{
						if (pixels[i] == 255 && pixels[i + 1] == 0 && pixels[i + 2] == 0 && pixels[i + 3] == 255)
							return true;
					}

					return false;
				}

				void Arrange(CGRect frame)
				{
					nativeButton.Frame = frame;
					layout.CrossPlatformArrange(new Rect(frame.X, frame.Y, frame.Width, frame.Height));
					nativeButton.LayoutIfNeeded();
				}
			});
		}

		[Theory]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Top)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Bottom)]
		public async Task StackedButtonTitleWrapsWithinHorizontalPadding(Button.ButtonContentLayout.ImagePosition imagePosition)
		{
			var button = new Button
			{
				Text = "Alpha Bravo",
				FontSize = 16,
				FontAutoScalingEnabled = false,
				LineBreakMode = LineBreakMode.WordWrap,
				Padding = 0,
				ContentLayout = new Button.ButtonContentLayout(imagePosition, 4)
			};
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var nativeButton = GetPlatformButton(handler);
				using var renderer = new UIGraphicsImageRenderer(new CGSize(12, 12));
				using var image = renderer.CreateImage(context => context.CGContext.FillRect(new CGRect(0, 0, 12, 12)));
				nativeButton.SetImage(image, UIControlState.Normal);

				var layout = (ICrossPlatformLayout)button;
				var wide = layout.CrossPlatformMeasure(120, 100);
				var narrow = layout.CrossPlatformMeasure(70, 100);
				Assert.True(narrow.Height > wide.Height);

				button.Padding = new Thickness(25, 0);
				Assert.Equal(narrow.Height, layout.CrossPlatformMeasure(120, 100).Height);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ConfiguredInsetsPreserveTheUnsetAxis(bool horizontal)
		{
			var button = new Button { Text = "Title", Padding = new Thickness(40), BorderWidth = 0 };
			var handler = await CreateHandlerAsync<ConfiguredAlignmentButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var layout = (ICrossPlatformLayout)button;
				var bounds = new Rect(0, 0, 300, 180);
				var platform = handler.PlatformView;
				var configuration = platform.Configuration!;
				var nativeInsets = new NSDirectionalEdgeInsets(6, 8, 10, 12);
				configuration.ContentInsets = nativeInsets;
				platform.Configuration = configuration;

				var property = horizontal ? Button.HorizontalTextAlignmentProperty : Button.VerticalTextAlignmentProperty;
				button.SetValue(property, TextAlignment.Start);
				layout.CrossPlatformArrange(bounds);
				Assert.Equal(horizontal ? new NSDirectionalEdgeInsets(6, 40, 10, 40) : new NSDirectionalEdgeInsets(40, 8, 40, 12),
					platform.Configuration.ContentInsets);

				configuration = platform.Configuration;
				configuration.ContentInsets = horizontal
					? new NSDirectionalEdgeInsets(16, 40, 20, 40)
					: new NSDirectionalEdgeInsets(40, 18, 40, 22);
				platform.Configuration = configuration;
				var other = horizontal ? Button.VerticalTextAlignmentProperty : Button.HorizontalTextAlignmentProperty;
				button.SetValue(other, TextAlignment.Start);
				layout.CrossPlatformArrange(bounds);
				Assert.Equal(new NSDirectionalEdgeInsets(40, 40, 40, 40), platform.Configuration.ContentInsets);

				button.ClearValue(property);
				layout.CrossPlatformArrange(bounds);
				Assert.Equal(horizontal ? new NSDirectionalEdgeInsets(40, 8, 40, 12) : new NSDirectionalEdgeInsets(6, 40, 10, 40),
					platform.Configuration.ContentInsets);
				button.ClearValue(other);
				layout.CrossPlatformArrange(bounds);
				Assert.Equal(horizontal ? new NSDirectionalEdgeInsets(16, 8, 20, 12) : new NSDirectionalEdgeInsets(6, 18, 10, 22),
					platform.Configuration.ContentInsets);
			});
		}

		[Theory]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Left, false)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Right, false)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Top, false)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Bottom, false)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Left, true)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Right, true)]
		public async Task ConfiguredImageRetainsPositionAndSpacing(Button.ButtonContentLayout.ImagePosition position, bool rtl)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<Button, ConfiguredAlignmentButtonHandler>()));
			var button = new Button
			{
				Text = "A\nB",
				ImageSource = "red.png",
				FontSize = 20,
				BackgroundColor = Colors.White,
				TextColor = Colors.Blue,
				WidthRequest = 310,
				HeightRequest = 260,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				Padding = new Thickness(20),
				FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
				ContentLayout = new Button.ButtonContentLayout(position, 12),
				HorizontalTextAlignment = TextAlignment.Center,
				VerticalTextAlignment = TextAlignment.Center
			};
			await CreateHandlerAndAddToWindow(button, async () =>
			{
				var platform = Assert.IsAssignableFrom<ButtonHandler>(button.Handler).PlatformView;
				await AssertHelpers.AssertEventually(() => platform.CurrentImage is not null && platform.Bounds.Width > 0);
				Assert.NotNull(platform.Configuration);
				((ICrossPlatformLayout)button).CrossPlatformArrange(new Rect(0, 0, platform.Bounds.Width, platform.Bounds.Height));
				platform.SetNeedsLayout();
				platform.LayoutIfNeeded();
				var bitmap = await button.AsRawBitmapAsync();
				var image = GetRenderedRedImageBounds(bitmap);
				var text = GetRenderedBlueTextBounds(bitmap);
				var imageOnLeft = position == Button.ButtonContentLayout.ImagePosition.Left ? !rtl : rtl;
				var imageOnTop = position == Button.ButtonContentLayout.ImagePosition.Top;
				var imageOnBottom = position == Button.ButtonContentLayout.ImagePosition.Bottom;
				var gap = imageOnTop ? text.Top - image.Bottom
					: imageOnBottom ? image.Top - text.Bottom
					: imageOnLeft ? text.Left - image.Right : image.Left - text.Right;

				Assert.True(imageOnTop ? image.Bottom < text.Top
					: imageOnBottom ? text.Bottom < image.Top
					: imageOnLeft ? image.Right < text.Left : text.Right < image.Left,
					$"{position}, RTL={rtl}: image {image} must be on the requested side of title {text}.");
				Assert.True(gap >= 6 && gap <= 24,
					$"{position}, RTL={rtl}: expected a visible 12-point image/title gap, got {gap} (image {image}, title {text}).");
			});
		}

		[Theory]
		[InlineData(true, TextAlignment.Start, ImageGroupHorizontalOverride.Both)]
		[InlineData(false, TextAlignment.Start, ImageGroupHorizontalOverride.Both)]
		[InlineData(true, TextAlignment.Justify, ImageGroupHorizontalOverride.Both)]
		[InlineData(true, TextAlignment.Justify, ImageGroupHorizontalOverride.Control)]
		[InlineData(true, TextAlignment.Justify, ImageGroupHorizontalOverride.Title)]
		public async Task ImageAndTextGroupHonorsAlignmentMapperCustomization(
			bool horizontal, TextAlignment horizontalAlignment, ImageGroupHorizontalOverride horizontalOverride)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler(typeof(Button), horizontalOverride switch
				{
					ImageGroupHorizontalOverride.Title => typeof(ImageGroupCustomizedTitleAlignmentButtonHandler),
					ImageGroupHorizontalOverride.Control => typeof(ImageGroupCustomizedControlAlignmentButtonHandler),
					_ => typeof(ImageGroupCustomizedAlignmentButtonHandler)
				})));
			var button = new Button
			{
				Text = horizontalAlignment == TextAlignment.Justify ? "A" : "A\nB",
				ImageSource = "red.png",
				FontSize = 20,
				BackgroundColor = Colors.White,
				TextColor = Colors.Blue,
				WidthRequest = 310,
				HeightRequest = 260,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				FlowDirection = FlowDirection.LeftToRight,
				Padding = new Thickness(20),
				ContentLayout = new Button.ButtonContentLayout(horizontalAlignment == TextAlignment.Justify
					? Button.ButtonContentLayout.ImagePosition.Right : Button.ButtonContentLayout.ImagePosition.Left, 12),
				HorizontalTextAlignment = horizontalAlignment,
				VerticalTextAlignment = TextAlignment.Start
			};
			await CreateHandlerAndAddToWindow(button, async () =>
			{
				var platform = Assert.IsAssignableFrom<ButtonHandler>(button.Handler).PlatformView;
				await AssertHelpers.AssertEventually(() => platform.CurrentImage is not null && platform.Bounds.Width > 0 && platform.Bounds.Height > 0);
				Assert.Null(platform.Configuration);
				((ICrossPlatformLayout)button).CrossPlatformArrange(new Rect(0, 0, platform.Bounds.Width, platform.Bounds.Height));
				platform.SetNeedsLayout();
				platform.LayoutIfNeeded();
				bool titleOnly = horizontalOverride is ImageGroupHorizontalOverride.Title;
				Assert.Equal(titleOnly ? UIControlContentHorizontalAlignment.Fill : UIControlContentHorizontalAlignment.Center,
					platform.HorizontalAlignment);
				Assert.Equal(UIControlContentVerticalAlignment.Center, platform.VerticalAlignment);

				var bitmap = await button.AsRawBitmapAsync();
				var image = GetRenderedRedImageBounds(bitmap);
				var text = GetRenderedBlueTextBounds(bitmap);
				if (horizontalAlignment == TextAlignment.Justify)
				{
					if (horizontalOverride is not ImageGroupHorizontalOverride.Control)
						Assert.Equal(UITextAlignment.Left, platform.TitleLabel.TextAlignment);
					var gap = image.Left - text.Right;
					var tolerance = horizontalOverride is ImageGroupHorizontalOverride.Both ? 10 : 4;
					Assert.True(Math.Abs(gap - button.ContentLayout.Spacing) <= tolerance,
						$"Expected a {button.ContentLayout.Spacing}-point gap, got {gap} (image {image}, title {text}).");
				}

				if (horizontal && !titleOnly)
				{
					var center = (Math.Min(image.Left, text.Left) + Math.Max(image.Right, text.Right)) / 2;
					Assert.InRange(center, (double)platform.Bounds.Width / 2 - 8, (double)platform.Bounds.Width / 2 + 8);
				}
				else if (!horizontal)
				{
					var center = (Math.Min(image.Top, text.Top) + Math.Max(image.Bottom, text.Bottom)) / 2;
					Assert.InRange(center, (double)platform.Bounds.Height / 2 - 8, (double)platform.Bounds.Height / 2 + 8);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ImageAndTextGroupPreservesUnsetAlignmentAxis(bool configured, bool setHorizontal)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (configured)
					handlers.AddHandler<Button, ConfiguredAlignmentButtonHandler>();
				else
					handlers.AddHandler<Button, LegacyImageGroupButtonHandler>();
			}));
			var button = new Button
			{
				Text = "A\nB",
				ImageSource = "red.png",
				LineBreakMode = LineBreakMode.WordWrap,
				FontSize = 20,
				BackgroundColor = Colors.White,
				TextColor = Colors.Blue,
				WidthRequest = 300,
				HeightRequest = 260,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				FlowDirection = FlowDirection.LeftToRight,
				BorderWidth = 0,
				Padding = new Thickness(12, 16, 20, 24),
				ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Right, 24)
			};

			await CreateHandlerAndAddToWindow(button, async () =>
			{
				var platform = Assert.IsAssignableFrom<ButtonHandler>(button.Handler).PlatformView;
				await AssertEventually(() => platform.CurrentImage is not null && platform.Bounds.Width > 0 && platform.Bounds.Height > 0);
				Assert.Equal(configured, platform.Configuration is not null);
				if (platform.Configuration is { } configuration)
				{
					// Match the managed layout before enabling alignment so only alignment changes.
					configuration.ImagePlacement = NSDirectionalRectEdge.Trailing;
					configuration.ImagePadding = 24;
					configuration.ContentInsets = new NSDirectionalEdgeInsets(16, 12, 24, 20);
					platform.Configuration = configuration;
				}
				platform.HorizontalAlignment = UIControlContentHorizontalAlignment.Right;
				platform.VerticalAlignment = UIControlContentVerticalAlignment.Bottom;

				async Task<(Rect Image, Rect Title)> CaptureAsync()
				{
					((ICrossPlatformLayout)button).CrossPlatformArrange(new Rect(0, 0, platform.Bounds.Width, platform.Bounds.Height));
					platform.SetNeedsLayout();
					platform.LayoutIfNeeded();
					var bitmap = await button.AsRawBitmapAsync();
					return (GetRenderedRedImageBounds(bitmap), GetRenderedBlueTextBounds(bitmap));
				}

				var property = setHorizontal ? Button.HorizontalTextAlignmentProperty : Button.VerticalTextAlignmentProperty;
				var before = await CaptureAsync();
				var beforeConfiguration = platform.Configuration;
				double ChangedPosition(Rect rect) => setHorizontal ? rect.Right : rect.Bottom;
				const double tolerance = 2;
				void AssertPreservedPosition(Rect expected, Rect actual)
				{
					var expectedStart = setHorizontal ? expected.Top : expected.Left;
					var actualStart = setHorizontal ? actual.Top : actual.Left;
					var expectedEnd = setHorizontal ? expected.Bottom : expected.Right;
					var actualEnd = setHorizontal ? actual.Bottom : actual.Right;
					Assert.InRange(actualStart, expectedStart - tolerance, expectedStart + tolerance);
					Assert.InRange(actualEnd, expectedEnd - tolerance, expectedEnd + tolerance);
				}

				foreach (var alignment in new[] { TextAlignment.Start, TextAlignment.Center })
				{
					button.SetValue(property, alignment);
					var aligned = await CaptureAsync();
					if (setHorizontal)
					{
						Assert.Equal(alignment == TextAlignment.Start ? UIControlContentHorizontalAlignment.Leading : UIControlContentHorizontalAlignment.Center,
							platform.HorizontalAlignment);
						Assert.Equal(UIControlContentVerticalAlignment.Bottom, platform.VerticalAlignment);
					}
					else
					{
						Assert.Equal(alignment == TextAlignment.Start ? UIControlContentVerticalAlignment.Top : UIControlContentVerticalAlignment.Center,
							platform.VerticalAlignment);
						Assert.Equal(UIControlContentHorizontalAlignment.Right, platform.HorizontalAlignment);
					}

					// A configuration lets UIKit lay out the contents jointly, so its native
					// alignment properties are the contract, not independent pixel coordinates.
					if (!configured)
					{
						Assert.True(ChangedPosition(before.Image) - ChangedPosition(aligned.Image) > 16,
							$"{alignment} should move the image away from its native edge: {before.Image} -> {aligned.Image}.");
						AssertPreservedPosition(before.Image, aligned.Image);
						AssertPreservedPosition(before.Title, aligned.Title);
					}
				}

				button.ClearValue(property);
				var cleared = await CaptureAsync();
				Assert.Equal(UIControlContentHorizontalAlignment.Right, platform.HorizontalAlignment);
				Assert.Equal(UIControlContentVerticalAlignment.Bottom, platform.VerticalAlignment);
				if (beforeConfiguration is not null)
				{
					var restoredConfiguration = platform.Configuration;
					Assert.NotNull(restoredConfiguration);
					Assert.Equal(beforeConfiguration.ContentInsets, restoredConfiguration.ContentInsets);
					Assert.Equal(beforeConfiguration.ImagePlacement, restoredConfiguration.ImagePlacement);
					Assert.Equal(beforeConfiguration.ImagePadding, restoredConfiguration.ImagePadding);
				}
				else
				{
					Assert.InRange(Math.Abs(ChangedPosition(before.Image) - ChangedPosition(cleared.Image)), 0, tolerance);
					AssertPreservedPosition(before.Image, cleared.Image);
					AssertPreservedPosition(before.Title, cleared.Title);
				}
			});
		}

		[Theory]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Left, false, false)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Top, false, false)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Right, false, false)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Bottom, false, false)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Left, true, false)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Top, true, false)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Right, true, false)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Bottom, true, false)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Left, false, true)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Top, false, true)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Right, false, true)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Bottom, false, true)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Left, true, true)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Top, true, true)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Right, true, true)]
		[InlineData(Button.ButtonContentLayout.ImagePosition.Bottom, true, true)]
		public async Task ImageAndTextGroupRendersAtRequestedAlignment(Button.ButtonContentLayout.ImagePosition position, bool rtl, bool configured)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					if (configured)
					{
						handlers.AddHandler<Button, ConfiguredAlignmentButtonHandler>();
					}
					else
					{
						handlers.AddHandler<Button, LegacyImageGroupButtonHandler>();
					}
				});
			});
			var button = new Button
			{
				Text = "A\nB",
				ImageSource = "red.png",
				LineBreakMode = LineBreakMode.WordWrap,
				FontSize = 20,
				BackgroundColor = Colors.White,
				WidthRequest = 300,
				HeightRequest = 260,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				BorderWidth = 0,
				Padding = new Thickness(24, 12, 8, 20),
				FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
				TextColor = Colors.Blue,
				ContentLayout = new Button.ButtonContentLayout(position, configured ? 8 : 24)
			};
			await CreateHandlerAndAddToWindow(button, async () =>
			{
				var platform = Assert.IsAssignableFrom<ButtonHandler>(button.Handler).PlatformView;
				await AssertHelpers.AssertEventually(() => platform.CurrentImage is not null && platform.Bounds.Width > 0 && platform.Bounds.Height > 0);
				var originalConfiguration = platform.Configuration;
				var originalContentInsets = originalConfiguration?.ContentInsets;
				Assert.Equal(configured, originalConfiguration is not null);
				(TextAlignment? Horizontal, TextAlignment? Vertical)[] alignments =
				[
					(TextAlignment.Start, TextAlignment.End),
					(TextAlignment.Center, TextAlignment.Center),
					(TextAlignment.End, TextAlignment.Start),
					(TextAlignment.Start, null),
					(null, TextAlignment.End)
				];
				foreach (var (horizontal, vertical) in alignments)
				{
					if (horizontal is { } h)
						button.HorizontalTextAlignment = h;
					else
						button.ClearValue(Button.HorizontalTextAlignmentProperty);
					if (vertical is { } v)
						button.VerticalTextAlignment = v;
					else
						button.ClearValue(Button.VerticalTextAlignmentProperty);
					var width = (double)platform.Bounds.Width;
					var height = (double)platform.Bounds.Height;
					((ICrossPlatformLayout)button).CrossPlatformArrange(new Rect(0, 0, width, height));
					platform.SetNeedsLayout();
					platform.LayoutIfNeeded();
					var imageFrame = platform.ImageView.ConvertRectToView(platform.ImageView.Bounds, platform);
					var text = platform.TitleLabel.ConvertRectToView(platform.TitleLabel.Bounds, platform);
					for (var repeat = 0; repeat < 2; repeat++)
					{
						platform.SetNeedsLayout();
						platform.LayoutIfNeeded();
						Assert.Equal(imageFrame, platform.ImageView.ConvertRectToView(platform.ImageView.Bounds, platform));
						Assert.Equal(text, platform.TitleLabel.ConvertRectToView(platform.TitleLabel.Bounds, platform));
					}
					var bitmap = await button.AsRawBitmapAsync();
					var image = GetRenderedRedImageBounds(bitmap);
					var ink = GetRenderedBlueTextBounds(bitmap);
					if (!configured)
					{
						var gap = position switch
						{
							Button.ButtonContentLayout.ImagePosition.Top => ink.Top - image.Bottom,
							Button.ButtonContentLayout.ImagePosition.Bottom => image.Top - ink.Bottom,
							_ when (position == Button.ButtonContentLayout.ImagePosition.Left) != rtl => ink.Left - image.Right,
							_ => image.Left - ink.Right
						};
						// A positive gap checks ordering; glyph bearings and line leading can increase the visible gap.
						Assert.True(Math.Abs(gap - button.ContentLayout.Spacing) <= 10,
							$"{position}, RTL={rtl}, alignment=({horizontal}, {vertical}): expected a {button.ContentLayout.Spacing}-point gap, got {gap} (image {image}, title {ink}).");
					}
					var left = Math.Min(image.Left, ink.Left);
					var top = Math.Min(image.Top, ink.Top);
					var group = new Rect(left, top,
						Math.Max(image.Right, ink.Right) - left, Math.Max(image.Bottom, ink.Bottom) - top);
					// Unlike UIKit's layout rectangles, the colored pixels omit the glyph bearings, leading and descent.
					const double tolerance = 8;
					var horizontalSpace = width - button.Padding.HorizontalThickness - group.Width;
					var verticalSpace = height - button.Padding.VerticalThickness - group.Height;
					if (horizontal.HasValue)
					{
						var expectedLeft = button.Padding.Left + horizontalSpace *
							(horizontal == TextAlignment.Center ? 0.5 : (horizontal == TextAlignment.End) != rtl ? 1 : 0);
						Assert.InRange(group.Left, expectedLeft - tolerance, expectedLeft + tolerance);
					}
					if (vertical.HasValue)
					{
						var expectedTop = button.Padding.Top + verticalSpace *
							(vertical == TextAlignment.Center ? 0.5 : vertical == TextAlignment.End ? 1 : 0);
						Assert.InRange(group.Top, expectedTop - tolerance, expectedTop + tolerance);
					}
				}
				button.ClearValue(Button.HorizontalTextAlignmentProperty);
				button.ClearValue(Button.VerticalTextAlignmentProperty);
				((ICrossPlatformLayout)button).CrossPlatformArrange(new Rect(0, 0, platform.Bounds.Width, platform.Bounds.Height));
				if (originalConfiguration is not null && platform.Configuration is { } configuration)
				{
					Assert.Equal(originalConfiguration.ImagePlacement, configuration.ImagePlacement);
					Assert.Equal(originalConfiguration.ImagePadding, configuration.ImagePadding);
					Assert.Equal(originalContentInsets, configuration.ContentInsets);
				}
			});
		}

		static Rect GetRenderedRedImageBounds(RawBitmap bitmap)
		{
			var left = bitmap.PixelWidth;
			var top = bitmap.PixelHeight;
			var right = -1;
			var bottom = -1;
			for (var y = 0; y < bitmap.PixelHeight; y++)
			{
				for (var x = 0; x < bitmap.PixelWidth; x++)
				{
					var offset = (y * bitmap.PixelWidth + x) * 4;
					if (bitmap.PixelBuffer[offset + 2] > 180 &&
						bitmap.PixelBuffer[offset + 1] < 80 && bitmap.PixelBuffer[offset] < 80)
					{
						left = Math.Min(left, x);
						right = Math.Max(right, x);
						top = Math.Min(top, y);
						bottom = Math.Max(bottom, y);
					}
				}
			}
			Assert.True(right >= left && bottom >= top, "The button image must render.");
			return new Rect(left / bitmap.Density, top / bitmap.Density,
				(right - left + 1) / bitmap.Density, (bottom - top + 1) / bitmap.Density);
		}

		static Rect GetRenderedBlueTextBounds(RawBitmap bitmap)
		{
			var left = bitmap.PixelWidth;
			var top = bitmap.PixelHeight;
			var right = -1;
			var bottom = -1;
			for (var y = 0; y < bitmap.PixelHeight; y++)
			{
				for (var x = 0; x < bitmap.PixelWidth; x++)
				{
					var offset = (y * bitmap.PixelWidth + x) * 4;
					if (bitmap.PixelBuffer[offset] > 180 &&
						bitmap.PixelBuffer[offset + 1] < 80 && bitmap.PixelBuffer[offset + 2] < 80)
					{
						left = Math.Min(left, x);
						right = Math.Max(right, x);
						top = Math.Min(top, y);
						bottom = Math.Max(bottom, y);
					}
				}
			}
			Assert.True(right >= left && bottom >= top, "The button title must render.");
			return new Rect(left / bitmap.Density, top / bitmap.Density,
				(right - left + 1) / bitmap.Density, (bottom - top + 1) / bitmap.Density);
		}

		[Fact]
		public async Task HorizontalJustificationCanBeChangedAndCleared()
		{
			var button = new Button { Text = "Words that wrap across several lines", LineBreakMode = LineBreakMode.WordWrap };
			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			await InvokeOnMainThreadAsync(() =>
			{
				var platform = handler.PlatformView;
				var originalHorizontal = platform.HorizontalAlignment;
				var originalTitle = platform.TitleLabel.TextAlignment;
				button.HorizontalTextAlignment = TextAlignment.Justify;
				Assert.Equal(UIControlContentHorizontalAlignment.Fill, platform.HorizontalAlignment);
				Assert.Equal(UITextAlignment.Justified, platform.TitleLabel.TextAlignment);
				button.Text = string.Empty;
				Assert.Equal(originalHorizontal, platform.HorizontalAlignment);
				Assert.Equal(originalTitle, platform.TitleLabel.TextAlignment);
				button.Text = "Restored words";
				Assert.Equal(UITextAlignment.Justified, platform.TitleLabel.TextAlignment);
				button.HorizontalTextAlignment = TextAlignment.End;
				Assert.Equal(UITextAlignment.Right, platform.TitleLabel.TextAlignment);
				button.ClearValue(Button.HorizontalTextAlignmentProperty);
				Assert.Equal(originalHorizontal, platform.HorizontalAlignment);
				Assert.Equal(originalTitle, platform.TitleLabel.TextAlignment);
			});
		}

		UIButton GetPlatformButton(ButtonHandler buttonHandler) =>
			(UIButton)buttonHandler.PlatformView;

		Task<string?> GetPlatformText(ButtonHandler buttonHandler)
		{
			return InvokeOnMainThreadAsync(() => GetPlatformButton(buttonHandler).CurrentTitle);
		}

		Task<(string? Value, double CharacterSpacing)> GetPlatformAttributedText(ButtonHandler buttonHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var attributedTitle = GetPlatformButton(buttonHandler).CurrentAttributedTitle;

				return (attributedTitle?.Value, attributedTitle?.GetCharacterSpacing() ?? 0);
			});
		}

		UILineBreakMode GetPlatformLineBreakMode(ButtonHandler buttonHandler) =>
			GetPlatformButton(buttonHandler).TitleLabel.LineBreakMode;

		Task<bool> GetPlatformIsVisible(ButtonHandler buttonHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformButton(buttonHandler);
				return !nativeView.Hidden;
			});
		}

		[Fact("Clicked works after GC")]
		public async Task ClickedWorksAfterGC()
		{
			bool fired = false;
			var button = new Button();
			button.Clicked += (sender, e) => fired = true;
			var handler = await CreateHandlerAsync<ButtonHandler>(button);

			await Task.Yield();
			GC.Collect();
			GC.WaitForPendingFinalizers();

			await InvokeOnMainThreadAsync(() => handler.PlatformView.SendActionForControlEvents(UIControlEvent.TouchUpInside));
			Assert.True(fired, "Button.Clicked did not fire!");
		}

		[Theory("Button with image lays out correctly")]
		[InlineData(true)]
		[InlineData(false)]
		public async Task ButtonWithImage(bool includeText)
		{
			var gridHeight = 300;
			var gridWidth = 300;

			var button = new Button { BackgroundColor = Colors.Yellow, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center };
			if (includeText)
			{
				button.Text = "Hello world!";
			}

			var layout = new Grid() { HeightRequest = gridHeight, WidthRequest = gridWidth, BackgroundColor = Colors.Blue };
			layout.Add(button);

			var buttonHandler = await CreateHandlerAsync<ButtonHandler>(button);
			var handler = await CreateHandlerAsync<LayoutHandler>(layout);

			await InvokeOnMainThreadAsync(async () =>
			{
				button.ImageSource = ImageSource.FromFile("red.png");

				// Wait for image to load and force the grid to measure itself again
				await Task.Delay(1000);

				// The layout and buttons are not connected to a window, so the measure invalidation won't propagate.
				// Therefore, we have to invalidate and measure the layout manually.
				layout.InvalidateMeasure();
				layout.Measure(double.PositiveInfinity, double.PositiveInfinity);

				await handler.ToPlatform().AssertContainsColor(Colors.Blue, MauiContext); // Grid renders
				await handler.ToPlatform().AssertContainsColor(Colors.Red, MauiContext); // Image within button renders
				await handler.ToPlatform().AssertContainsColor(Colors.Yellow, MauiContext); // Button renders
			});

			// red.png is 100x100
			Assert.True(button.Width > 100, $"Button should have larger width than its image. Exepected: 100>, was {button.Width}");
			Assert.True(button.Height > 100, $"Button should have larger height than its image. Exepected: 100>, was {button.Height}");

			Assert.True(button.Width < gridWidth, $"Button shouldn't occupy entire layout width. Expected: {gridWidth}<, was {button.Width}");
			Assert.True(button.Height < gridHeight, $"Button shouldn't occupy entire layout height. Expected: {gridHeight}<, was {button.Height}");
		}

		[Theory]
		[InlineData(false, TextTransform.Default, "Initial", "Updated")]
		[InlineData(true, TextTransform.Default, "Initial", "Updated")]
		[InlineData(false, TextTransform.Uppercase, "INITIAL", "UPDATED")]
		[Description("The Text property of a Button should update the native attributed title when CharacterSpacing is applied")]
		public async Task TextUpdatesAttributedTitleWhenCharacterSpacingApplied(bool useContentLayout, TextTransform textTransform, string initialText, string updatedText)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Button, ButtonHandler>();
				});
			});

			var button = new Button
			{
				Text = "Initial",
				CharacterSpacing = 15,
				TextTransform = textTransform
			};

			if (useContentLayout)
				button.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Right, 8);

			await CreateHandlerAndAddToWindow(button, async () =>
			{
				var handler = Assert.IsType<ButtonHandler>(button.Handler);
				var initialAttributedText = await GetPlatformAttributedText(handler);

				Assert.Equal(initialText, initialAttributedText.Value);
				Assert.Equal(button.CharacterSpacing, initialAttributedText.CharacterSpacing);

				button.Text = "Updated";
				var updatedAttributedText = await GetPlatformAttributedText(handler);

				Assert.Equal(updatedText, updatedAttributedText.Value);
				Assert.Equal(button.CharacterSpacing, updatedAttributedText.CharacterSpacing);
			});
		}

		[Fact]
		[Description("Changing the Text of a Button in a window should not fade its title label out")]
		public async Task TextChangeKeepsTitleLabelVisible()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Button, ButtonHandler>();
				});
			});

			var button = new Button { Text = "Initial" };

			await CreateHandlerAndAddToWindow<ButtonHandler>(button, async handler =>
			{
				var titleLabel = GetPlatformButton(handler).TitleLabel;
				await AssertEventually(() => titleLabel.Bounds.Width > 0);

				button.Text = "Updated with a much longer title";

				// A system UIButton cross-fades its title on change. The fade-out sets the label's
				// alpha to 0 and only the animation's completion restores it.
				Assert.Equal(1, (double)titleLabel.Alpha);
				Assert.Null(titleLabel.Layer.AnimationForKey("opacity"));
			});
		}

		[Fact]
		[Description("The CornerRadius of a Button should match with native CornerRadius")]
		public async Task ButtonCornerRadius()
		{
			var button = new Button
			{
				CornerRadius = 15,
			};
			var expectedValue = button.CornerRadius.TopLeft;

			var handler = await CreateHandlerAsync<ButtonHandler>(button);
			var nativeView = GetPlatformButton(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				var platformCornerRadius = nativeView.Layer.CornerRadius;
				Assert.Equal(expectedValue, (double)platformCornerRadius);
			});
		}
	}
}
