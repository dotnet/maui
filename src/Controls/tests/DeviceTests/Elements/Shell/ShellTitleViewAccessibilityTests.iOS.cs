#if IOS || MACCATALYST
using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform.Compatibility;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Shell)]
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
	public class ShellTitleViewAccessibilityTests : ControlsHandlerTestBase
	{
		// https://github.com/dotnet/maui/issues/29714
		[Fact]
		public async Task TitleViewAccessibilityGroupingSurvivesNavigationBetweenPages()
		{
			EnsureHandlerCreated(builder => builder.SetupShellHandlers());

			var firstPage = await InvokeOnMainThreadAsync(() => new TitledPage("First"));
			var secondPage = await InvokeOnMainThreadAsync(() => new TitledPage("Second"));
			var shell = await InvokeOnMainThreadAsync(() => new Shell
			{
				FlyoutBehavior = FlyoutBehavior.Disabled,
				CurrentItem = firstPage
			});

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async handler =>
			{
				await OnLoadedAsync(firstPage);
				await GetRenderedTitleContainerAsync(handler, shell, firstPage);

				// The reported VoiceOver trap occurs after navigating between two custom titles.
				await shell.Navigation.PushAsync(secondPage, false).WaitAsync(TimeSpan.FromSeconds(5));
				await OnNavigatedToAsync(secondPage);
				var secondContainer = await GetRenderedTitleContainerAsync(handler, shell, secondPage);
				AssertTitleAndBodyAccessibility(secondContainer, secondPage);

				await shell.Navigation.PopAsync(false).WaitAsync(TimeSpan.FromSeconds(5));
				await OnNavigatedToAsync(firstPage);
				var firstContainer = await GetRenderedTitleContainerAsync(handler, shell, firstPage);
				AssertTitleAndBodyAccessibility(firstContainer, firstPage);
			});
		}

		static async Task<UIView> GetRenderedTitleContainerAsync(ShellRenderer handler, Shell shell, TitledPage page)
		{
			UIView container = null;
			await AssertEventually(() =>
			{
				var itemRenderer = ((IShellContext)handler).CurrentShellItemRenderer as ShellItemRenderer;
				var sectionRenderer = itemRenderer?.CurrentRenderer as ShellSectionRenderer;
				var candidate = sectionRenderer?.TopViewController?.NavigationItem?.TitleView;
				var title = page.CustomTitle.Handler?.PlatformView as UIView;
				var window = candidate?.Window;

				if (shell.CurrentPage != page || window is null || title is null ||
					!title.IsDescendantOfView(candidate) ||
					candidate.Bounds.Width <= 0 || candidate.Bounds.Height <= 0 ||
					!IsRendered(page.Heading, window) ||
					!IsRendered(page.LeftAction, window) ||
					!IsRendered(page.RightAction, window) ||
					!IsRendered(page.BodyAction, window))
					return false;

				container = candidate;
				return true;
			}, timeout: 5000, message: $"{page.Title}'s Shell TitleView and content were not rendered in the window.");

			return container;
		}

		static bool IsRendered(View view, UIWindow window) =>
			view.Handler?.PlatformView is UIView native &&
			native.Window == window && native.Bounds.Width > 0 && native.Bounds.Height > 0;

		static void AssertTitleAndBodyAccessibility(UIView container, TitledPage page)
		{
			Assert.True(container.ShouldGroupAccessibilityChildren,
				$"{page.Title}'s rendered navigation title must group its accessibility children so VoiceOver can leave the title.");
			Assert.False(container.IsAccessibilityElement, "The title container must not replace its children with a single accessibility element.");
			Assert.False(container.AccessibilityElementsHidden, "The title container must not hide its accessibility children.");

			AssertAccessibleDescendant(container, page.LeftAction, $"{page.Title} left action");
			AssertAccessibleDescendant(container, page.Heading, $"{page.Title} heading");
			AssertAccessibleDescendant(container, page.RightAction, $"{page.Title} right action");

			var nativePage = Assert.IsAssignableFrom<UIView>(page.Handler?.PlatformView);
			var nativeBody = AssertAccessibleDescendant(nativePage, page.BodyAction, $"{page.Title} body action");
			Assert.Same(container.Window, nativeBody.Window);
			Assert.False(nativeBody.IsDescendantOfView(container), "The page body must remain outside the grouped title.");
		}

		static UIView AssertAccessibleDescendant(UIView root, View view, string label)
		{
			var native = Assert.IsAssignableFrom<UIView>(view.Handler?.PlatformView);
			Assert.True(native.IsDescendantOfView(root), $"{label} must be in the expected native subtree.");
			Assert.True(native.IsAccessibilityElement, $"{label} must remain a separate accessibility element.");
			Assert.Equal(label, native.AccessibilityLabel);

			for (var ancestor = native; ancestor != root; ancestor = ancestor.Superview)
			{
				Assert.False(ancestor.Hidden, $"{label} has a hidden native ancestor.");
				Assert.False(ancestor.AccessibilityElementsHidden, $"{label} has an accessibility-hidden ancestor.");
				if (ancestor != native)
					Assert.False(ancestor.IsAccessibilityElement, $"{label} is hidden behind an ancestor accessibility element.");
			}

			Assert.False(root.AccessibilityElementsHidden);
			Assert.False(root.IsAccessibilityElement);
			return native;
		}

		sealed class TitledPage : ContentPage
		{
			public HorizontalStackLayout CustomTitle { get; }
			public Label Heading { get; }
			public Button LeftAction { get; }
			public Button RightAction { get; }
			public Button BodyAction { get; }

			public TitledPage(string title)
			{
				Title = title;
				LeftAction = new Button { Text = "A", WidthRequest = 48, HeightRequest = 40 };
				Heading = new Label { Text = title, VerticalTextAlignment = TextAlignment.Center };
				RightAction = new Button { Text = "B", WidthRequest = 48, HeightRequest = 40 };
				BodyAction = new Button { Text = "Body action" };

				SemanticProperties.SetDescription(LeftAction, $"{title} left action");
				SemanticProperties.SetDescription(Heading, $"{title} heading");
				SemanticProperties.SetDescription(RightAction, $"{title} right action");
				SemanticProperties.SetDescription(BodyAction, $"{title} body action");

				// UIKit can report its default control accessibility as false when VoiceOver is off.
				// Explicit opt-in lets the device test inspect the real native children in that case.
				AutomationProperties.SetIsInAccessibleTree(LeftAction, true);
				AutomationProperties.SetIsInAccessibleTree(Heading, true);
				AutomationProperties.SetIsInAccessibleTree(RightAction, true);
				AutomationProperties.SetIsInAccessibleTree(BodyAction, true);

				CustomTitle = new HorizontalStackLayout
				{
					Spacing = 4,
					Children = { LeftAction, Heading, RightAction }
				};
				Shell.SetTitleView(this, CustomTitle);
				Content = new VerticalStackLayout
				{
					Padding = 16,
					Children = { BodyAction }
				};
			}
		}
	}
}
#endif
