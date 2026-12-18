using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class ShellToolbarTests : ShellTestBase
	{
		[Fact]
		public async Task ShellToolbarItemsMergeWithPage()
		{
			var toolbarItem1 = new ToolbarItem("Foo1", "Foo.png", () => { });
			var toolbarItem2 = new ToolbarItem("Foo2", "Foo.png", () => { });
			var toolbarItem3 = new ToolbarItem("Foo2", "Foo.png", () => { });

			var firstPage = new ContentPage
			{
				ToolbarItems = { toolbarItem2 }
			};

			var secondPage = new ContentPage
			{
				ToolbarItems = { toolbarItem3 }
			};

			var shell = new TestShell(firstPage)
			{
				ToolbarItems = {
					toolbarItem1
				}
			};

			var toolbar = shell.Toolbar;
			Assert.Contains(toolbarItem1, toolbar.ToolbarItems);
			Assert.Contains(toolbarItem2, toolbar.ToolbarItems);
			Assert.Equal(2, toolbar.ToolbarItems.Count());

			await shell.Navigation.PushAsync(secondPage);
			Assert.Contains(toolbarItem1, toolbar.ToolbarItems);
			Assert.Contains(toolbarItem3, toolbar.ToolbarItems);
			Assert.Equal(2, toolbar.ToolbarItems.Count());
		}

		[Fact]
		public async Task UnchangedToolbarItemsDoNotNotifyOnNavigation()
		{
			var item = new ToolbarItem { Text = "Action" };
			var shell = new TestShell(new ContentPage()) { ToolbarItems = { item } };
			var toolbar = Assert.IsType<ShellToolbar>(shell.Toolbar);
			var originalItems = toolbar.ToolbarItems;
			int changes = 0;
			toolbar.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Toolbar.ToolbarItems))
					changes++;
			};

			toolbar.ApplyChanges();
			await shell.Navigation.PushAsync(new ContentPage());
			await shell.Navigation.PopAsync();

			Assert.Equal(0, changes);
			Assert.Same(originalItems, toolbar.ToolbarItems);
			Assert.Same(item, Assert.Single(toolbar.ToolbarItems));
		}

		[Fact]
		public void ToolbarItemCollectionChangesAreApplied()
		{
			var first = new ToolbarItem { Text = "First", Priority = 0 };
			var second = new ToolbarItem { Text = "Second", Priority = 1 };
			var replacement = new ToolbarItem { Text = "Replacement", Priority = 1 };
			var page = new ContentPage { ToolbarItems = { first } };
			var shell = new TestShell(page);
			var toolbar = shell.Toolbar;
			int changes = 0;
			toolbar.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Toolbar.ToolbarItems))
					changes++;
			};

			page.ToolbarItems.Add(second);
			Assert.Equal(1, changes);
			Assert.Equal(new[] { first, second }, toolbar.ToolbarItems);

			page.ToolbarItems[1] = replacement;
			Assert.Equal(2, changes);
			Assert.Equal(new[] { first, replacement }, toolbar.ToolbarItems);

			page.ToolbarItems.Remove(first);
			Assert.Equal(3, changes);
			Assert.Same(replacement, Assert.Single(toolbar.ToolbarItems));
		}

		[Fact]
		public void ToolbarItemPriorityChangesUpdateOrder()
		{
			var first = new ToolbarItem { Text = "First", Priority = 0 };
			var second = new ToolbarItem { Text = "Second", Priority = 1 };
			var page = new ContentPage { ToolbarItems = { first, second } };
			var shell = new TestShell(page);
			var toolbar = Assert.IsType<ShellToolbar>(shell.Toolbar);

			second.Priority = -1;
			toolbar.ApplyChanges();

			Assert.Equal(new[] { second, first }, toolbar.ToolbarItems);
		}

		[Fact]
		public async Task BackButtonExecutesCommand()
		{
			var pushedPage = new ContentPage();
			TestShell testShell = new TestShell(new ContentPage());
			var window = new Window()
			{
				Page = testShell
			};

			bool commandExecuted = false;
			string parameter = String.Empty;
			var command = new Command((p) =>
			{
				parameter = $"{p}";
				commandExecuted = true;
			});

			var backButtonBehavior = new BackButtonBehavior()
			{
				Command = command,
				CommandParameter = "PARAMETER"
			};

			await testShell.Navigation.PushAsync(pushedPage);
			Shell.SetBackButtonBehavior(pushedPage, backButtonBehavior);

			(window as IWindow).BackButtonClicked();

			// Validate that we didn't navigate back and only the
			// Command was executed
			Assert.Equal(pushedPage, testShell.CurrentPage);
			Assert.True(commandExecuted);
			Assert.Equal("PARAMETER", parameter);
		}

		[Fact]
		public async Task BackButtonDisabledWhenCommandDisabled()
		{
			var page = new ContentPage();
			TestShell testShell = new TestShell(new ContentPage());
			await testShell.Navigation.PushAsync(page);

			var backButtonBehavior = new BackButtonBehavior();
			Shell.SetBackButtonBehavior(page, backButtonBehavior);
			Assert.True(testShell.Toolbar.BackButtonEnabled);

			bool canExecute = false;
			backButtonBehavior.Command = new Command(() => { }, () => canExecute);
			Assert.False(testShell.Toolbar.BackButtonEnabled);
			canExecute = true;
			(backButtonBehavior.Command as Command).ChangeCanExecute();
			Assert.True(testShell.Toolbar.BackButtonEnabled);
		}

		[Fact]
		public async Task BackButtonBehaviorCommandFromPoppedPageIsCorrectlyUnsubscribedFrom()
		{
			var firstPage = new ContentPage();
			var secondPage = new ContentPage();
			bool canExecute = true;
			var backButtonBehavior = new BackButtonBehavior();
			TestShell testShell = new TestShell(firstPage);

			await testShell.Navigation.PushAsync(secondPage);

			Shell.SetBackButtonBehavior(secondPage, backButtonBehavior);

			backButtonBehavior.Command = new Command(() => { }, () => canExecute);

			await testShell.Navigation.PopAsync();

			canExecute = false;
			(backButtonBehavior.Command as Command).ChangeCanExecute();

			Assert.True(testShell.Toolbar.BackButtonEnabled);
		}

		[Fact]
		public async Task BackButtonUpdatesWhenSetToNewCommand()
		{
			var firstPage = new ContentPage();
			var secondPage = new ContentPage();
			bool canExecute = true;
			var backButtonBehavior = new BackButtonBehavior();
			TestShell testShell = new TestShell(firstPage);

			await testShell.Navigation.PushAsync(secondPage);

			Shell.SetBackButtonBehavior(secondPage, backButtonBehavior);

			backButtonBehavior.Command = new Command(() => { }, () => true);
			Assert.True(testShell.Toolbar.BackButtonEnabled);
			backButtonBehavior.Command = new Command(() => { }, () => false);
			Assert.False(testShell.Toolbar.BackButtonEnabled);
			backButtonBehavior.Command = null;
			Assert.True(testShell.Toolbar.BackButtonEnabled);
		}

		[Fact]
		public async Task ShellToolbarUpdatesFromNewBackButtonBehavior()
		{
			var page = new ContentPage();
			TestShell testShell = new TestShell(new ContentPage());
			await testShell.Navigation.PushAsync(page);

			Assert.True(testShell.Toolbar.BackButtonVisible);
			var backButtonBehavior = new BackButtonBehavior()
			{
				IsVisible = false,
			};

			Shell.SetBackButtonBehavior(page, backButtonBehavior);
			Assert.False(testShell.Toolbar.BackButtonVisible);
		}

		[Fact]
		public async Task ShellToolbarUpdatesFromPropertyChanged()
		{
			var page = new ContentPage();
			TestShell testShell = new TestShell(new ContentPage());
			Shell.SetBackButtonBehavior(page, new BackButtonBehavior());
			await testShell.Navigation.PushAsync(page);

			Assert.True(testShell.Toolbar.IsVisible);
			var backButtonBehavior = new BackButtonBehavior()
			{
				IsVisible = true,
			};

			Shell.SetBackButtonBehavior(page, backButtonBehavior);
			Assert.True(testShell.Toolbar.BackButtonVisible);
			backButtonBehavior.IsVisible = false;
			Assert.False(testShell.Toolbar.BackButtonVisible);
		}

		[Fact]
		public void NavBarIsVisibleUpdates()
		{
			var page = new ContentPage() { Title = "Test" };
			var testShell = new TestShell(page);
			var toolBar = testShell.Toolbar;
			Assert.True(toolBar.IsVisible); // visible by default

			// Change the Shell
			Shell.SetNavBarIsVisible(testShell, false);
			Assert.False(toolBar.IsVisible);
			testShell.ClearValue(Shell.NavBarIsVisibleProperty);
			Assert.True(toolBar.IsVisible); // back to default

			// Change the Page's parent
			Shell.SetNavBarIsVisible(page.Parent, false);
			Assert.False(toolBar.IsVisible);
			page.Parent.ClearValue(Shell.NavBarIsVisibleProperty);
			Assert.True(toolBar.IsVisible); // back to default

			// Change the Page
			Shell.SetNavBarIsVisible(page, false);
			Assert.False(toolBar.IsVisible);
			page.ClearValue(Shell.NavBarIsVisibleProperty);
			Assert.True(toolBar.IsVisible); // back to default
		}

		[Fact]
		public async Task BackButtonBehaviorWithSeparateInterfaceEventStillUpdatesToolbar()
		{
			var page = new ContentPage();
			var shell = new TestShell(new ContentPage());
			await shell.Navigation.PushAsync(page);

			var behavior = new BackButtonBehaviorWithSeparateInterfaceEvent();
			Shell.SetBackButtonBehavior(page, behavior);
			Assert.True(shell.Toolbar.BackButtonVisible);

			behavior.IsEnabled = false;
			behavior.IsVisible = false;
			behavior.AccessibilityLabel = "Return";

			Assert.False(shell.Toolbar.BackButtonEnabled);
			Assert.False(shell.Toolbar.BackButtonVisible);
			Assert.Equal("Return", shell.Toolbar.BackButtonAccessibilityLabel);
		}

		sealed class BackButtonBehaviorWithSeparateInterfaceEvent : BackButtonBehavior, INotifyPropertyChanged
		{
			event PropertyChangedEventHandler INotifyPropertyChanged.PropertyChanged
			{
				add { }
				remove { }
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SharedBackButtonBehaviorUnsubscribesWhenShellIsCollected(bool setOnShell)
		{
			var behavior = new BackButtonBehavior();
			var subscriberCount = GetPropertyChangedSubscriberCount(behavior);
			var reference = CreateShellWithSharedBackButtonBehavior(behavior, setOnShell, subscriberCount);

			Assert.False(await reference.WaitForCollect());
			GC.WaitForPendingFinalizers();
			Assert.Equal(subscriberCount, GetPropertyChangedSubscriberCount(behavior));
			GC.KeepAlive(behavior);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateShellWithSharedBackButtonBehavior(BackButtonBehavior behavior, bool setOnShell, int subscriberCount)
		{
			var page = new ContentPage();
			var shell = new Shell();
			Shell.SetBackButtonBehavior(setOnShell ? shell : page, behavior);
			shell.Items.Add(page);
			Assert.Same(page, ((ShellToolbar)shell.Toolbar).CurrentPage);
			Assert.Equal(subscriberCount + 1, GetPropertyChangedSubscriberCount(behavior));
			return new WeakReference(shell);
		}

		static int GetPropertyChangedSubscriberCount(BackButtonBehavior behavior)
		{
			var field = typeof(BindableObject).GetField(nameof(BindableObject.PropertyChanged), BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(field);
			var handlers = (PropertyChangedEventHandler)field.GetValue(behavior);
			return handlers?.GetInvocationList().Length ?? 0;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void PreviousBackButtonBehaviorUnsubscribesImmediately(bool replaceBehavior)
		{
			var page = new ContentPage();
			var shell = new Shell();
			var behavior = new BackButtonBehavior();
			var subscriberCount = GetPropertyChangedSubscriberCount(behavior);
			Shell.SetBackButtonBehavior(page, behavior);
			shell.Items.Add(page);
			Assert.Equal(subscriberCount + 1, GetPropertyChangedSubscriberCount(behavior));

			Shell.SetBackButtonBehavior(page, replaceBehavior ? new BackButtonBehavior() : null);

			Assert.Equal(subscriberCount, GetPropertyChangedSubscriberCount(behavior));
			GC.KeepAlive(shell);
		}

		[Fact]
		public async Task BackButtonBehaviorReleasedWhenCurrentPageRemoved()
		{
			var shell = new Shell();
			var (pageReference, behaviorReference) = RemovePageWithBackButtonBehavior(shell);

			Assert.Null(((ShellToolbar)shell.Toolbar).CurrentPage);
			Assert.False(await pageReference.WaitForCollect());
			Assert.False(await behaviorReference.WaitForCollect());
			GC.KeepAlive(shell);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static (WeakReference Page, WeakReference Behavior) RemovePageWithBackButtonBehavior(Shell shell)
		{
			var behavior = new BackButtonBehavior();
			var page = new ContentPage();
			Shell.SetBackButtonBehavior(page, behavior);
			var content = new ShellContent { Content = page };
			shell.Items.Add(content);
			Assert.Same(page, ((ShellToolbar)shell.Toolbar).CurrentPage);

			content.Content = null;
			return (new WeakReference(page), new WeakReference(behavior));
		}

		[Fact]
		public void BackButtonBehaviorUpdatesAfterGarbageCollectionAndReplacement()
		{
			var page = new ContentPage();
			var shell = new Shell();
			var behavior = new BackButtonBehavior();
			Shell.SetBackButtonBehavior(page, behavior);
			shell.Items.Add(page);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			behavior.IsEnabled = false;
			Assert.False(shell.Toolbar.BackButtonEnabled);

			var replacement = new BackButtonBehavior();
			Shell.SetBackButtonBehavior(page, replacement);
			Assert.True(shell.Toolbar.BackButtonEnabled);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			replacement.IsEnabled = false;
			Assert.False(shell.Toolbar.BackButtonEnabled);
			replacement.AccessibilityLabel = "Return";
			Assert.Equal("Return", shell.Toolbar.BackButtonAccessibilityLabel);
		}

		[Fact]
		public void BackButtonBehaviorSet()
		{
			var page = new ContentPage();

			Assert.Null(Shell.GetBackButtonBehavior(page));

			var backButtonBehavior = new BackButtonBehavior();

			Shell.SetBackButtonBehavior(page, backButtonBehavior);

			Assert.Equal(backButtonBehavior, Shell.GetBackButtonBehavior(page));
		}

		[Fact]
		public void BackButtonBehaviorBindingContextPropagation()
		{
			object bindingContext = new object();
			var page = new ContentPage();
			var backButtonBehavior = new BackButtonBehavior();

			Shell.SetBackButtonBehavior(page, backButtonBehavior);
			page.BindingContext = bindingContext;

			Assert.Equal(page.BindingContext, backButtonBehavior.BindingContext);
		}

		[Fact]
		public void BackButtonBehaviorBindingContextPropagationWithExistingBindingContext()
		{
			object bindingContext = new object();
			var page = new ContentPage();
			var backButtonBehavior = new BackButtonBehavior();

			page.BindingContext = bindingContext;
			Shell.SetBackButtonBehavior(page, backButtonBehavior);

			Assert.Equal(page.BindingContext, backButtonBehavior.BindingContext);
		}

		[Fact]
		public async Task TitleAndTitleViewAreMutuallyExclusive()
		{
			var contentPage = new ContentPage() { Title = "Test Title" };
			var titleView = new VerticalStackLayout();

			TestShell testShell = new TestShell(contentPage);
			var window = new Window()
			{
				Page = testShell
			};

			var toolbar = testShell.Toolbar;
			Assert.Equal("Test Title", toolbar.Title);
			Shell.SetTitleView(contentPage, titleView);
			Assert.Empty(toolbar.Title);
			Assert.Equal(titleView, toolbar.TitleView);
			Shell.SetTitleView(contentPage, null);
			Assert.Equal("Test Title", toolbar.Title);
		}

		[Fact]
		public void ShellTitleReflectsCurrentPageTitleForTitleViewBindings()
		{
			var contentPage = new ContentPage() { Title = "Test Title" };
			var label = new Label();
			var titleView = new VerticalStackLayout()
			{
				Children =
				{
					label
				}
			};

			TestShell testShell = new TestShell(contentPage);
			_ = new Window()
			{
				Page = testShell
			};

			label.SetBinding(Label.TextProperty, new Binding(nameof(Shell.Title), source: testShell));
			Shell.SetTitleView(contentPage, titleView);

			Assert.Empty(testShell.Toolbar.Title);
			Assert.Equal("Test Title", testShell.Title);
			Assert.Equal("Test Title", label.Text);

			contentPage.Title = "Updated Test Title";

			Assert.Equal("Updated Test Title", testShell.Title);
			Assert.Equal("Updated Test Title", label.Text);
		}

		// Regression test for https://github.com/dotnet/maui/issues/36562
		// PR #35800 made ShellToolbar mirror the current page's title into Shell.Title (via
		// SetValueFromRenderer) so TitleView bindings like {Binding Title, Source={x:Reference Shell}}
		// resolve correctly. That mirrored value leaked into the native window title
		// (ITitledElement.Title), which previously stayed empty in this scenario, breaking Shell UI
		// tests around title/flyout layout on macOS/Windows.
		[Fact]
		public void WindowNativeTitleDoesNotLeakToolbarMirroredPageTitle()
		{
			var contentPage = new ContentPage() { Title = "Test Title" };
			var titleView = new VerticalStackLayout();

			TestShell testShell = new TestShell(contentPage);
			var window = new Window()
			{
				Page = testShell
			};

			Shell.SetTitleView(contentPage, titleView);

			// Shell.Title is mirrored from the page for TitleView binding purposes...
			Assert.Equal("Test Title", testShell.Title);

			// ...but that mirrored value must NOT leak into the native window title fallback.
			Assert.Null(((ITitledElement)window).Title);

			contentPage.Title = "Updated Test Title";
			Assert.Equal("Updated Test Title", testShell.Title);
			Assert.Null(((ITitledElement)window).Title);
		}

		[Fact]
		public void ShellTitleBindingIsNotOverwrittenByCurrentPageTitle()
		{
			var contentPage = new ContentPage() { Title = "Page Title" };
			var titleView = new VerticalStackLayout();
			var viewModel = new TestShellViewModel() { Text = "App Title" };

			TestShell testShell = new TestShell(contentPage);
			_ = new Window()
			{
				Page = testShell
			};

			testShell.SetBinding(Shell.TitleProperty, new Binding(nameof(TestShellViewModel.Text), BindingMode.TwoWay, source: viewModel));
			Shell.SetTitleView(contentPage, titleView);

			Assert.Empty(testShell.Toolbar.Title);
			Assert.Equal("App Title", testShell.Title);
			Assert.Equal("App Title", viewModel.Text);

			contentPage.Title = "Updated Page Title";

			Assert.Equal("App Title", testShell.Title);
			Assert.Equal("App Title", viewModel.Text);
		}

		[Fact]
		public void ContentPageColorsPropagateToShellToolbar()
		{
			var contentPage = new ContentPage() { Title = "Test Title" };
			Shell.SetBackgroundColor(contentPage, Colors.Green);
			Shell.SetTitleColor(contentPage, Colors.Pink);
			Shell.SetForegroundColor(contentPage, Colors.Orange);

			TestShell testShell = new TestShell(contentPage);
			_ = new Window() { Page = testShell };
			var toolbar = testShell.Toolbar;

			Assert.Equal(Colors.Green, (toolbar.BarBackground as SolidColorBrush).Color);
			Assert.Equal(Colors.Orange, toolbar.IconColor);
			Assert.Equal(Colors.Pink, toolbar.BarTextColor);
		}

		[Fact]
		public void ToolBarShouldBeVisibleWithEmptyTitleAndFlyoutBehaviorSetToFlyout()
		{
			TestShell testShell = new TestShell()
			{
				CurrentItem = new FlyoutItem()
				{
					CurrentItem = new ContentPage()
				}
			};

			_ = new Window() { Page = testShell };
			var toolbar = testShell.Toolbar;

			Assert.True(toolbar.IsVisible);
		}
		[Fact]
		public void BackButtonBehaviorAccessibilityLabelSet()
		{
			var backButtonBehavior = new BackButtonBehavior()
			{
				AccessibilityLabel = "Navigate Back"
			};

			Assert.Equal("Navigate Back", backButtonBehavior.AccessibilityLabel);
		}

		[Fact]
		public void BackButtonBehaviorAccessibilityLabelDefaultIsNull()
		{
			var backButtonBehavior = new BackButtonBehavior();
			Assert.Null(backButtonBehavior.AccessibilityLabel);
		}

		[Fact]
		public async Task BackButtonBehaviorAccessibilityLabelPropagatesToToolbar()
		{
			var page = new ContentPage();
			TestShell testShell = new TestShell(new ContentPage());
			await testShell.Navigation.PushAsync(page);

			var backButtonBehavior = new BackButtonBehavior()
			{
				AccessibilityLabel = "Return to Home"
			};

			Shell.SetBackButtonBehavior(page, backButtonBehavior);
			Assert.Equal("Return to Home", testShell.Toolbar.BackButtonAccessibilityLabel);
		}

		[Fact]
		public async Task BackButtonBehaviorAccessibilityLabelUpdatesOnPropertyChanged()
		{
			var page = new ContentPage();
			TestShell testShell = new TestShell(new ContentPage());
			var backButtonBehavior = new BackButtonBehavior()
			{
				AccessibilityLabel = "Initial"
			};

			Shell.SetBackButtonBehavior(page, backButtonBehavior);
			await testShell.Navigation.PushAsync(page);

			Assert.Equal("Initial", testShell.Toolbar.BackButtonAccessibilityLabel);

			backButtonBehavior.AccessibilityLabel = "Updated";
			Assert.Equal("Updated", testShell.Toolbar.BackButtonAccessibilityLabel);
		}
	}
}
