using System;
using System.Threading.Tasks;
using CoreAnimation;
using CoreGraphics;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using ObjCRuntime;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CheckBoxHandlerTests
	{
		protected override MauiAppBuilder ConfigureBuilder(MauiAppBuilder builder) =>
			base.ConfigureBuilder(builder).ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<LayoutStub, LayoutHandler>();
				handlers.AddHandler<SwitchStub, SwitchHandler>();
			});

		[Fact]
		public Task NativeCaptionUsesUIKitAlignmentUnlessContentSuppliesText()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var checkBox = new CheckBoxStub { IsChecked = true };
				var handler = CreateHandler(checkBox);
				var native = GetNativeCheckBox(handler);
				native.Frame = new CGRect(0, 0, 300, 60);
				native.SemanticContentAttribute = UISemanticContentAttribute.ForceLeftToRight;
				native.SetTitle("Native", UIControlState.Normal);
				native.LayoutSubviews();
				Assert.True(native.ImageView.Frame.X > 60);

				checkBox.Content = "Managed";
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				native.LayoutSubviews();
				Assert.True(native.ImageView.Frame.X < 44);

				checkBox.Content = null;
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				native.SetTitle("Native again", UIControlState.Normal);
				native.LayoutSubviews();
				Assert.True(native.ImageView.Frame.X > 60);
			});
		}

		[Fact]
		public Task ReusingCheckBoxHandlerDisconnectsDiscardedSwitchContent()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var previousContent = new SwitchStub();
				var previous = new CheckBoxStub { Content = previousContent };
				var handler = CreateHandler(previous);
				var oldSwitchHandler = previousContent.Handler;
				Assert.NotNull(oldSwitchHandler.PlatformView);
				var oldSwitchRoot = Assert.IsAssignableFrom<UIView>(oldSwitchHandler.ContainerView);
				Assert.NotNull(oldSwitchRoot.Superview);

				handler.SetVirtualView(new CheckBoxStub { Content = new SwitchStub() });

				Assert.Same(previousContent, previous.Content);
				Assert.Null(previousContent.Handler);
				Assert.Null(oldSwitchHandler.PlatformView);
				Assert.Null(oldSwitchRoot.Superview);
			});
		}

		[Fact]
		public Task ViewContentTapRecognizerFollowsNativeAttachment()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler(new CheckBoxStub { Content = new LabelStub { Text = "Content" } });
				var host = handler.ContainerView;
				using var parent = new UIView();
				parent.AddSubview(host);
				Assert.IsType<UITapGestureRecognizer>(Assert.Single(host.GestureRecognizers));

				host.RemoveFromSuperview();
				Assert.Empty(host.GestureRecognizers ?? Array.Empty<UIGestureRecognizer>());

				parent.AddSubview(host);
				Assert.IsType<UITapGestureRecognizer>(Assert.Single(host.GestureRecognizers));
				host.RemoveFromSuperview();
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		public Task ContentWrapsAtExplicitWidthWhenMeasuredInAWideRow(bool useView, bool useClip)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				const string text = "This checkbox caption should wrap onto several lines when the width is set.";
				var label = useView ? new LabelStub { Text = text, Width = double.NaN, Height = double.NaN } : null;
				var checkBox = new CheckBoxStub
				{
					Width = double.NaN,
					Height = double.NaN,
					Content = label is not null ? label : text,
					Clip = useClip ? new RectangleShapeStub(10, 10) : null,
				};
				var handler = CreateHandler(checkBox);
				if (label is not null)
				{
					var nativeLabel = Assert.IsAssignableFrom<MauiLabel>(label.Handler.PlatformView);
					nativeLabel.Lines = 0;
					nativeLabel.LineBreakMode = UILineBreakMode.WordWrap;
				}

				var wide = handler.GetDesiredSize(800, double.PositiveInfinity);

				checkBox.Width = 115;
				handler.UpdateValue(nameof(IView.Width));
				var narrow = handler.GetDesiredSize(800, double.PositiveInfinity);

				Assert.Equal(115d, narrow.Width);
				Assert.True(narrow.Height > wide.Height);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ContentCanRequestParentRemeasureForSafeAreaChanges(bool useClip)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var content = new LayoutStub { Clip = useClip ? new RectangleShapeStub(40, 40) : null };
				var handler = CreateHandler(new CheckBoxStub { Content = content });
				var native = Assert.IsAssignableFrom<MauiView>(content.Handler.PlatformView);
				var group = GetNativeCheckBox(handler).Superview;
				if (useClip)
				{
					var wrapper = Assert.IsType<WrapperView>(native.Superview);
					Assert.Same(group, wrapper.Superview);
				}
				else
				{
					Assert.Same(group, native.Superview);
				}

				Assert.True(native.IsFinalMeasureHandledBySuperView());
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task GlyphOnlyWithContainerMeasuresAtImageSize(bool useShadow)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var checkBox = new CheckBoxStub { IsChecked = true, Width = double.NaN, Height = double.NaN };
				if (useShadow)
					checkBox.Shadow = new ShadowStub { Paint = new SolidPaint(Colors.Black), Radius = 2, Opacity = 1 };
				else
					checkBox.Clip = new RectangleShapeStub(10, 10);

				var handler = CreateHandler(checkBox);
				var host = handler.ContainerView;
				Assert.NotNull(host);
				var image = GetNativeCheckBox(handler).ImageView.Image;
				Assert.NotNull(image);
				var expected = new Size(image.Size.Width, image.Size.Height);

				Assert.Equal(expected, handler.GetDesiredSize(double.PositiveInfinity, double.PositiveInfinity));
				Assert.Equal(new Size(10, 10), handler.GetDesiredSize(10, 30));

				checkBox.Content = new LabelStub { Text = "View content" };
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				Assert.True(handler.GetDesiredSize(double.PositiveInfinity, double.PositiveInfinity).Width > expected.Width);

				checkBox.Content = null;
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				Assert.Same(host, handler.ContainerView);
				Assert.Equal(expected, handler.GetDesiredSize(double.PositiveInfinity, double.PositiveInfinity));
			});
		}

		[Theory]
		[InlineData(UISemanticContentAttribute.ForceRightToLeft)]
		[InlineData(UISemanticContentAttribute.ForceLeftToRight)]
		public Task RightToLeftContentIsPlacedBesideGlyph(UISemanticContentAttribute groupDirection)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var content = new LabelStub { Text = "Content" };
				var handler = CreateHandler(new CheckBoxStub { Content = content, FlowDirection = FlowDirection.RightToLeft });
				var host = handler.ContainerView;
				return host.AttachAndRun(() =>
				{
					var glyph = GetNativeCheckBox(handler);
					glyph.Superview.SemanticContentAttribute = groupDirection;
					host.Frame = new CGRect(0, 0, 220, 60);
					host.LayoutSubviews();

					var child = Assert.IsAssignableFrom<UIView>(content.Handler.PlatformView);
					Assert.Equal(UIUserInterfaceLayoutDirection.RightToLeft, glyph.EffectiveUserInterfaceLayoutDirection);
					Assert.True(child.Frame.Width > 0);
					Assert.True(child.Frame.Right < glyph.Frame.Left);
				});
			});
		}

		[Fact]
		public Task ClipMasksGlyphAndViewContentTogether()
		{
			return InvokeOnMainThreadAsync(async () =>
			{
				var content = new LabelStub { Text = "Clipped content" };
				var checkBox = new CheckBoxStub { Content = content, Clip = new RectangleShapeStub(10, 10) };
				var handler = CreateHandler(checkBox);
				var host = handler.ContainerView;
				host.Frame = new CGRect(0, 0, 200, 60);
				host.LayoutSubviews();

				var glyph = GetNativeCheckBox(handler);
				var child = Assert.IsAssignableFrom<UIView>(content.Handler.PlatformView);
				var group = glyph.Superview;
				Assert.Same(group, child.Superview);
				Assert.Same(host, group.Superview);
				await checkBox.AssertHasContainer(true);
				var mask = Assert.IsAssignableFrom<CAShapeLayer>(group.Layer.Mask);
				Assert.Equal(group.Bounds.Size, mask.Path.BoundingBox.Size);

				checkBox.Clip = null;
				handler.UpdateValue(nameof(IView.Clip));
				Assert.Null(group.Layer.Mask);

				checkBox.Content = "Text";
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				Assert.Null(handler.ContainerView);
				Assert.Null(glyph.Superview);
				Assert.Null(child.Superview);
				await checkBox.AssertHasContainer(false);

				checkBox.Content = content;
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				Assert.NotSame(group, glyph.Superview);
				Assert.Same(glyph.Superview, child.Superview);
			});
		}

		[Fact(DisplayName = "Accessibility Value Sets Correctly")]
		public async Task AccessibilityValueSetsCorrectly()
		{
			var checkboxStub = new CheckBoxStub()
			{
				IsChecked = true
			};

			var onValue = await GetValueAsync(checkboxStub, (handler) => GetNativeCheckBox(handler).AccessibilityValue);
			await SetValueAsync(checkboxStub, false, (handler, value) =>
			{
				handler.VirtualView.IsChecked = value;
				handler.UpdateValue(nameof(ICheckBox.IsChecked));
			});
			var offValue = await GetValueAsync(checkboxStub, (handler) => GetNativeCheckBox(handler).AccessibilityValue);

			Assert.Equal("1", onValue);
			Assert.Equal("0", offValue);
		}

		[Fact(DisplayName = "Accessibility Traits Init Correctly")]
		public async Task AccessibilityTraitsSetWithHeading()
		{
			var checkboxStub = new CheckBoxStub()
			{
				IsChecked = true,
				Semantics = new Semantics() { HeadingLevel = SemanticHeadingLevel.Level4 }
			};

			var traits = await GetValueAsync(checkboxStub, (handler) => GetNativeCheckBox(handler).AccessibilityTraits);
			var expectedTraits = await InvokeOnMainThreadAsync(() => new UISwitch().AccessibilityTraits);

			Assert.True(traits.HasFlag(expectedTraits));
			Assert.True(traits.HasFlag(UIAccessibilityTrait.Header));
		}


		MauiCheckBox GetNativeCheckBox(CheckBoxHandler checkBoxHandler) =>
			(MauiCheckBox)checkBoxHandler.PlatformView;

		bool GetNativeIsChecked(CheckBoxHandler checkBoxHandler) =>
			GetNativeCheckBox(checkBoxHandler).IsChecked;

		async Task ValidateColor(ICheckBox checkBoxStub, Color color, Action action = null)
		{
			var expected = await GetValueAsync(checkBoxStub, handler =>
			{
				var native = GetNativeCheckBox(handler);
				action?.Invoke();
				return native.CheckBoxTintColor;
			});
			Assert.Equal(expected, color);
		}

		[Fact(DisplayName = "Foreground Resets to Default When Set to Null")]
		public async Task ForegroundResetsToDefaultWhenSetToNull()
		{
			var checkBoxStub = new CheckBoxStub
			{
				Foreground = new SolidPaint(Colors.Red),
				IsChecked = true
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler(checkBoxStub);
				var native = GetNativeCheckBox(handler);

				// Confirm that the red tint was applied initially
				Assert.NotNull(native.CheckBoxTintColor);

				// Simulate a dynamic Color = null (Foreground reset to default)
				checkBoxStub.Foreground = null;
				handler.UpdateValue(nameof(ICheckBox.Foreground));

				// After reset, the native tint must be null so iOS reverts to its inherited default
				Assert.Null(native.CheckBoxTintColor);
			});
		}

		[Fact(DisplayName = "Layout Sets The Image Only When It Changes")]
		public async Task LayoutSetsTheImageOnlyWhenItChanges()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var checkBox = new ImageCountingCheckBox { Frame = new CGRect(0, 0, 44, 44) };

				checkBox.LayoutIfNeeded();
				var uncheckedImage = checkBox.ImageForState(UIControlState.Normal);
				Assert.NotNull(uncheckedImage);
				AssertLayoutKeepsImage(checkBox);

				checkBox.IsChecked = true;
				var checkedImage = checkBox.ImageForState(UIControlState.Normal);
				Assert.NotSame(uncheckedImage, checkedImage);
				Assert.Equal(UIImageRenderingMode.AlwaysTemplate, checkedImage.RenderingMode);
				AssertLayoutKeepsImage(checkBox);

				// A disabled check box with a color draws it in the image.
				checkBox.CheckBoxTintColor = Colors.Red;
				checkBox.Enabled = false;
				var disabledImage = checkBox.ImageForState(UIControlState.Normal);
				Assert.NotSame(checkedImage, disabledImage);
				Assert.Equal(UIImageRenderingMode.AlwaysOriginal, disabledImage.RenderingMode);
				AssertLayoutKeepsImage(checkBox);

				checkBox.Enabled = true;
				Assert.Same(checkedImage, checkBox.ImageForState(UIControlState.Normal));
				AssertLayoutKeepsImage(checkBox);
			});

			static void AssertLayoutKeepsImage(ImageCountingCheckBox checkBox)
			{
				var image = checkBox.ImageForState(UIControlState.Normal);
				var imagesSet = checkBox.ImagesSet;

				for (var i = 0; i < 3; i++)
				{
					checkBox.SetNeedsLayout();
					checkBox.LayoutIfNeeded();
				}

				Assert.Equal(imagesSet, checkBox.ImagesSet);
				Assert.Same(image, checkBox.ImageForState(UIControlState.Normal));
			}
		}

		class ImageCountingCheckBox : MauiCheckBox
		{
			public int ImagesSet { get; private set; }

			public override void SetImage(UIImage image, UIControlState forState)
			{
				ImagesSet++;
				base.SetImage(image, forState);
			}
		}
	}
}