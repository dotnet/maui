using System;
using System.Collections.Generic;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class PageBackButtonOverrideTests : BaseTestFixture
	{
		public static IEnumerable<object[]> FrameworkPages() =>
		[
			[typeof(Page)],
			[typeof(ContentPage)],
			[typeof(TemplatedPage)],
			[typeof(NavigationPage)],
			[typeof(FlyoutPage)],
			[typeof(TabbedPage)],
			[typeof(Shell)],
		];

		[Theory]
		[MemberData(nameof(FrameworkPages))]
		public void FrameworkPagesDoNotReportAnOverride(Type pageType)
		{
			var page = (Page)Activator.CreateInstance(pageType);
			Assert.False(page.HasBackButtonPressedOverride);
		}

		public static IEnumerable<object[]> AppPages() =>
		[
			[typeof(PlainContentPage), false],
			[typeof(OverridingContentPage), true],
			[typeof(DerivedFromOverridingContentPage), true],
			[typeof(PlainNavigationPage), false],
			[typeof(OverridingNavigationPage), true],
			[typeof(PlainFlyoutPage), false],
			[typeof(OverridingFlyoutPage), true],
			[typeof(PlainTabbedPage), false],
			[typeof(OverridingTabbedPage), true],
			[typeof(PlainShell), false],
			[typeof(OverridingShell), true],
			[typeof(SealedOverridingShell), true],
			[typeof(PlainDirectPage), false],
			[typeof(OverridingDirectPage), true],
		];

		[Theory]
		[MemberData(nameof(AppPages))]
		public void AppPagesReportOnlyTheirOwnOverrides(Type pageType, bool expected)
		{
			var page = (Page)Activator.CreateInstance(pageType);
			Assert.Equal(expected, page.HasBackButtonPressedOverride);
		}

		[Fact]
		public void BaseCallFromNavigationPageOverrideStillPops()
		{
			var root = new ContentPage();
			var navPage = new BaseCallingNavigationPage(root);
			_ = new TestWindow(navPage);
			navPage.Navigation.PushAsync(new ContentPage(), false).GetAwaiter().GetResult();

			Assert.True(navPage.SendBackButtonPressed());
			Assert.True(navPage.OverrideCalled);
			Assert.Same(root, navPage.CurrentPage);
		}

		[Fact]
		public void BaseCallFromFlyoutPageOverrideStillRaisesBackButtonPressed()
		{
			var flyoutPage = new BaseCallingFlyoutPage
			{
				Flyout = new ContentPage { Title = "Flyout" },
				Detail = new ContentPage(),
				IsPlatformEnabled = true,
			};
			var raised = false;
			flyoutPage.BackButtonPressed += (_, args) =>
			{
				raised = true;
				args.Handled = true;
			};

			Assert.True(flyoutPage.SendBackButtonPressed());
			Assert.True(flyoutPage.OverrideCalled);
			Assert.True(raised);
		}

		[Fact]
		public void BaseCallFromTabbedPageOverrideStillForwardsToCurrentPage()
		{
			var current = new OverridingContentPage();
			var tabbedPage = new BaseCallingTabbedPage();
			tabbedPage.Children.Add(current);

			Assert.True(tabbedPage.SendBackButtonPressed());
			Assert.True(tabbedPage.OverrideCalled);
			Assert.True(current.Called);
		}

		class PlainContentPage : ContentPage { }

		class OverridingContentPage : ContentPage
		{
			public bool Called { get; private set; }

			protected override bool OnBackButtonPressed() => Called = true;
		}

		class DerivedFromOverridingContentPage : OverridingContentPage { }

		class PlainNavigationPage : NavigationPage
		{
			public PlainNavigationPage() : base(new ContentPage()) { }
		}

		class OverridingNavigationPage : NavigationPage
		{
			public OverridingNavigationPage() : base(new ContentPage()) { }

			protected override bool OnBackButtonPressed() => true;
		}

		class BaseCallingNavigationPage : NavigationPage
		{
			public BaseCallingNavigationPage(Page root) : base(root) { }

			public bool OverrideCalled { get; private set; }

			protected override bool OnBackButtonPressed()
			{
				OverrideCalled = true;
				return base.OnBackButtonPressed();
			}
		}

		class PlainFlyoutPage : FlyoutPage { }

		class OverridingFlyoutPage : FlyoutPage
		{
			protected override bool OnBackButtonPressed() => true;
		}

		class BaseCallingFlyoutPage : FlyoutPage
		{
			public bool OverrideCalled { get; private set; }

			protected override bool OnBackButtonPressed()
			{
				OverrideCalled = true;
				return base.OnBackButtonPressed();
			}
		}

		class PlainTabbedPage : TabbedPage { }

		class OverridingTabbedPage : TabbedPage
		{
			protected override bool OnBackButtonPressed() => true;
		}

		class BaseCallingTabbedPage : TabbedPage
		{
			public bool OverrideCalled { get; private set; }

			protected override bool OnBackButtonPressed()
			{
				OverrideCalled = true;
				return base.OnBackButtonPressed();
			}
		}

		class PlainShell : Shell { }

		class OverridingShell : Shell
		{
			protected override bool OnBackButtonPressed() => true;
		}

		sealed class SealedOverridingShell : Shell
		{
			protected override bool OnBackButtonPressed() => true;
		}

		class PlainDirectPage : Page { }

		class OverridingDirectPage : Page
		{
			protected override bool OnBackButtonPressed() => true;
		}
	}
}
