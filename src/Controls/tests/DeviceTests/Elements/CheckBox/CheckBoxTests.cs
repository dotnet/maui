using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.CheckBox)]
	public partial class CheckBoxTests : ControlsHandlerTestBase
	{
		void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CheckBox, CheckBoxHandler>();
				});
			});
		}

#if ANDROID || IOS || MACCATALYST
#if IOS || MACCATALYST
		[Fact]
		public Task InheritingContentFollowsParentFlowDirectionChanges()
		{
			var content = new HorizontalStackLayout { Children = { new Label { Text = "Content" } } };
			var checkBox = new CheckBox { Content = content };
			var layout = new VerticalStackLayout { Children = { checkBox } };
			var parent = new VerticalStackLayout { Children = { layout } };

			return AttachAndRun(parent, _ =>
			{
				Assert.Equal(FlowDirection.MatchParent, checkBox.FlowDirection);
				Assert.Equal(FlowDirection.MatchParent, content.FlowDirection);
				var child = Assert.IsAssignableFrom<UIKit.UIView>(content.Handler.PlatformView);
				var glyph = Assert.IsAssignableFrom<UIKit.UIView>(checkBox.Handler.PlatformView);
				var nativeParent = Assert.IsAssignableFrom<UIKit.UIView>(parent.Handler.PlatformView);
				Assert.Equal(UIKit.UISemanticContentAttribute.Unspecified, nativeParent.SemanticContentAttribute);
				var originalDirection = child.EffectiveUserInterfaceLayoutDirection;

				layout.FlowDirection = FlowDirection.RightToLeft;
				Assert.Equal(UIKit.UIUserInterfaceLayoutDirection.RightToLeft, glyph.EffectiveUserInterfaceLayoutDirection);
				Assert.Equal(UIKit.UIUserInterfaceLayoutDirection.RightToLeft, child.EffectiveUserInterfaceLayoutDirection);
				layout.FlowDirection = FlowDirection.MatchParent;
				Assert.Equal(UIKit.UISemanticContentAttribute.Unspecified, glyph.SemanticContentAttribute);
				Assert.Equal(UIKit.UISemanticContentAttribute.Unspecified, child.SemanticContentAttribute);
				Assert.Equal(originalDirection, child.EffectiveUserInterfaceLayoutDirection);
			});
		}
#endif

		[Fact]
		public Task InheritingContentFollowsCheckBoxFlowDirectionChanges()
		{
			var content = new HorizontalStackLayout { Children = { new Label { Text = "Content" } } };
			var checkBox = new CheckBox { Content = content };
			var layout = new VerticalStackLayout { FlowDirection = FlowDirection.LeftToRight, Children = { checkBox } };

			return AttachAndRun(layout, async _ =>
			{
				Assert.Equal(FlowDirection.MatchParent, content.FlowDirection);
				await AssertNativeDirection(FlowDirection.LeftToRight);
				checkBox.FlowDirection = FlowDirection.RightToLeft;
				await AssertNativeDirection(FlowDirection.RightToLeft);
				checkBox.FlowDirection = FlowDirection.LeftToRight;
				await AssertNativeDirection(FlowDirection.LeftToRight);
			});

			Task AssertNativeDirection(FlowDirection expected)
			{
#if ANDROID
				var native = Assert.IsAssignableFrom<global::Android.Views.View>(content.Handler.PlatformView);
				var nativeDirection = expected == FlowDirection.RightToLeft
					? global::Android.Views.LayoutDirection.Rtl : global::Android.Views.LayoutDirection.Ltr;
				return AssertHelpers.AssertEventually(() => native.LayoutDirection == nativeDirection,
					message: $"Expected the Android content layout to inherit {expected}.");
#else
				var native = Assert.IsAssignableFrom<UIKit.UIView>(content.Handler.PlatformView);
				Assert.Equal(expected == FlowDirection.RightToLeft ? UIKit.UIUserInterfaceLayoutDirection.RightToLeft : UIKit.UIUserInterfaceLayoutDirection.LeftToRight,
					native.EffectiveUserInterfaceLayoutDirection);
				return Task.CompletedTask;
#endif
			}
		}

		[Fact]
		public Task GestureManagerFollowsContainerWhenContentChanges()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var checkBox = new CheckBox
				{
					Content = "Text",
					GestureRecognizers = { new TapGestureRecognizer() },
				};
				var handler = CreateHandler<CheckBoxHandler>(checkBox);
				var gestures = checkBox.GestureManagerForTesting;
				var textManager = gestures.GesturePlatformManager;
				Assert.NotNull(textManager);
				Assert.Null(handler.ContainerView);

				checkBox.Content = new Label { Text = "View content" };
				var contentManager = gestures.GesturePlatformManager;
				Assert.NotNull(handler.ContainerView);
				Assert.NotNull(contentManager);
				Assert.NotSame(textManager, contentManager);

				checkBox.Content = "Text again";
				Assert.Null(handler.ContainerView);
				Assert.NotNull(gestures.GesturePlatformManager);
				Assert.NotSame(contentManager, gestures.GesturePlatformManager);
			});
		}
#endif

#if ANDROID || WINDOWS
		[Fact]
		public Task ChildRemovedCanMoveContentToAnotherConnectedCheckBox()
		{
			var content = new Label { Text = "Moved content", Clip = new RectangleGeometry(new Rect(0, 0, 40, 20)) };
			var source = new CheckBox { Content = content };
			var destination = new CheckBox();
			var layout = new VerticalStackLayout { Children = { source, destination } };

			return AttachAndRun(layout, _ =>
			{
				var childHandler = content.Handler;
				Assert.NotNull(childHandler);
				Assert.NotNull(destination.Handler);
				source.ChildRemoved += (_, args) => destination.Content = args.Element;

				source.Content = null;

				Assert.Null(source.Content);
				Assert.Same(content, destination.Content);
				Assert.Same(destination, content.Parent);
				Assert.Same(childHandler, content.Handler);
			});
		}
#endif

		[Theory("Checkbox Background Updates Correctly With BackgroundColor Property"
#if WINDOWS
			,Skip = "Failing"
#endif
			)]
		[InlineData("#FF0000")]
		[InlineData("#00FF00")]
		[InlineData("#0000FF")]
		public async Task UpdatingCheckBoxBackgroundColorUpdatesBackground(string colorStr)
		{
			var color = Color.Parse(colorStr);

			var checkBox = new CheckBox
			{
				BackgroundColor = Colors.HotPink
			};

			checkBox.BackgroundColor = color;

			await ValidateHasColor<CheckBoxHandler>(checkBox, color);
		}

		[Fact]
		[Description("The Opacity property of a CheckBox should match with native Opacity")]
		public async Task VerifyCheckBoxOpacityProperty()
		{
			var checkBox = new CheckBox
			{
				Opacity = 0.35f
			};
			var expectedValue = checkBox.Opacity;

			var handler = await CreateHandlerAsync<CheckBoxHandler>(checkBox);
			await InvokeOnMainThreadAsync(async () =>
			{
				var nativeOpacityValue = await GetPlatformOpacity(handler);
				Assert.Equal(expectedValue, nativeOpacityValue);
			});
		}

		[Fact]
		[Description("The IsVisible property of a CheckBox should match with native IsVisible")]
		public async Task VerifyCheckBoxIsVisibleProperty()
		{
			var checkBox = new CheckBox();
			checkBox.IsVisible = false;
			var expectedValue = checkBox.IsVisible;

			var handler = await CreateHandlerAsync<CheckBoxHandler>(checkBox);
			await InvokeOnMainThreadAsync(async () =>
   			{
				   var isVisible = await GetPlatformIsVisible(handler);
				   Assert.Equal(expectedValue, isVisible);
			   });
		}
	}
}