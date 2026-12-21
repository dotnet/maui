using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.CheckBox)]
	public partial class CheckBoxHandlerTests : CoreHandlerTestBase<CheckBoxHandler, CheckBoxStub>
	{
#if ANDROID || IOS || MACCATALYST || WINDOWS
		[Fact]
		public Task ReplacingContentDetachesItsCurrentNativeWrapper()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var content = new LabelStub { Text = "Original" };
				var replacement = new LabelStub { Text = "Replacement" };
				var checkBox = new CheckBoxStub { Content = content };
				var handler = CreateHandler(checkBox);
				var childHandler = content.Handler;

				void ReplaceContent()
				{
					content.Shadow = new ShadowStub { Paint = new SolidPaint(Colors.Black), Radius = 2, Opacity = 1 };
					childHandler.UpdateValue(nameof(IView.Shadow));
					var wrapper = childHandler.ContainerView;
					Assert.NotNull(wrapper);
					Assert.NotNull(GetNativeParent(wrapper));

					checkBox.Content = replacement;
					handler.UpdateValue(nameof(ICheckBoxContent.Content));
					Assert.Null(GetNativeParent(wrapper));
					Assert.NotNull(GetNativeParent(replacement.Handler.PlatformView));

#if WINDOWS
					checkBox.Content = content;
					handler.UpdateValue(nameof(ICheckBoxContent.Content));
#else
					CreateHandler(new CheckBoxStub { Content = content });
#endif
					Assert.NotNull(GetNativeParent(wrapper));
				}

#if WINDOWS
				return handler.PlatformView.AttachAndRun(ReplaceContent, handler.MauiContext);
#else
				ReplaceContent();
#endif
			});
		}

		static object GetNativeParent(object nativeView) =>
#if ANDROID
			((global::Android.Views.View)nativeView).Parent;
#elif IOS || MACCATALYST
			((UIKit.UIView)nativeView).Superview;
#else
			Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent((Microsoft.UI.Xaml.DependencyObject)nativeView);
#endif
#endif

#if ANDROID || IOS || MACCATALYST
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task OpacityFollowsContainerWhenContentChanges(bool startsWithView)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var label = new LabelStub { Text = "View" };
				var checkBox = new CheckBoxStub { Content = startsWithView ? label : "Text", Opacity = 0.5 };
				var handler = CreateHandler(checkBox);
				var native = GetNativeCheckBox(handler);
				if (startsWithView)
				{
					Assert.NotNull(handler.ContainerView);
					Assert.Equal(0.5, (double)handler.ContainerView.Alpha);
					Assert.Equal(1.0, (double)native.Alpha);

					checkBox.Content = "Text";
					handler.UpdateValue(nameof(ICheckBoxContent.Content));
				}

				Assert.Null(handler.ContainerView);
				Assert.Equal(0.5, (double)native.Alpha);

				checkBox.Content = label;
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				Assert.NotNull(handler.ContainerView);
				Assert.Equal(0.5, (double)handler.ContainerView.Alpha);
				Assert.Equal(1.0, (double)native.Alpha);

				checkBox.Content = "Text again";
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				Assert.Null(handler.ContainerView);
				Assert.Equal(0.5, (double)native.Alpha);
			});
		}
#endif

		[Theory(DisplayName = "IsChecked Initializes Correctly")]
		[InlineData(true)]
		[InlineData(false)]
		public async Task IsCheckedInitializesCorrectly(bool isChecked)
		{
			var checkBoxStub = new CheckBoxStub()
			{
				IsChecked = isChecked
			};

			await ValidatePropertyInitValue(checkBoxStub, () => checkBoxStub.IsChecked, GetNativeIsChecked, checkBoxStub.IsChecked);
		}

		[Fact(DisplayName = "Foreground Initializes Correctly")]
		public async Task ForegroundInitializesCorrectly()
		{
			var checkBoxStub = new CheckBoxStub()
			{
				Foreground = new SolidPaint(Colors.Red),
				IsChecked = true
			};

			await ValidateColor(checkBoxStub, Colors.Red);
		}

		[Theory(DisplayName = "Foreground Updates Correctly")]
		[InlineData(0xFFFF0000)]
		[InlineData(0xFF0000FF)]
		public async Task ForegroundUpdatesCorrectly(uint color)
		{
			var checkBoxStub = new CheckBoxStub
			{
				Foreground = new SolidPaint(Colors.Black),
				IsChecked = true
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler(checkBoxStub);
				var expected = Color.FromUint(color);
				checkBoxStub.Foreground = new SolidPaint(expected);
				handler.UpdateValue(nameof(checkBoxStub.Foreground));
				await ValidateColor(checkBoxStub, expected);
			});
		}
	}
}