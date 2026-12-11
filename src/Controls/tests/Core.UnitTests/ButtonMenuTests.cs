using System;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class ButtonMenuTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void MenuInheritsBindingContextAndIsReplaced(bool imageButton)
		{
			var button = CreateButton(imageButton);
			var context = new object();
			button.BindingContext = context;
			var item = new MenuFlyoutItem { Text = "Open" };
			var subItem = new MenuFlyoutSubItem { Text = "More" };
			subItem.Add(item);
			var menu = new MenuFlyout { subItem };

			FlyoutBase.SetMenu(button, menu);

			Assert.Same(menu, ((IButton)button).Menu);
			Assert.Same(button, menu.Parent);
			Assert.Same(context, item.BindingContext);

			var replacement = new MenuFlyout();
			FlyoutBase.SetMenu(button, replacement);

			Assert.Null(menu.Parent);
			Assert.Same(button, replacement.Parent);
			Assert.Same(context, replacement.BindingContext);
			Assert.Same(replacement, ((IButton)button).Menu);

			button.ClearValue(FlyoutBase.MenuProperty);
			Assert.Null(((IButton)button).Menu);
			Assert.Null(replacement.Parent);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void SharedMenuKeepsItsParentUntilBothPropertiesAreCleared(bool imageButton, bool clearPrimaryFirst)
		{
			var button = CreateButton(imageButton);
			var item = new MenuFlyoutItem();
			var menu = new MenuFlyout { item };
			var first = clearPrimaryFirst ? FlyoutBase.MenuProperty : FlyoutBase.ContextFlyoutProperty;
			var second = clearPrimaryFirst ? FlyoutBase.ContextFlyoutProperty : FlyoutBase.MenuProperty;

			button.SetValue(first, menu);
			button.SetValue(second, menu);
			Assert.Same(menu, Assert.Single(button.LogicalChildrenInternal));

			button.ClearValue(first);
			var context = new object();
			button.BindingContext = context;
			Assert.Same(button, menu.Parent);
			Assert.Same(context, item.BindingContext);

			button.ClearValue(second);
			Assert.Null(menu.Parent);
			Assert.Empty(button.LogicalChildrenInternal);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void MenuReplacesClickedAndCommandUntilRemoved(bool imageButton)
		{
			var button = CreateButton(imageButton);
			var commandCount = 0;
			var clickCount = 0;
			button.SetValue(Button.CommandProperty, new Command(() => commandCount++));
			if (button is Button textButton)
				textButton.Clicked += (_, _) => clickCount++;
			else if (button is ImageButton image)
				image.Clicked += (_, _) => clickCount++;

			FlyoutBase.SetMenu(button, new MenuFlyout());
			((IButtonController)button).SendClicked();
			Assert.Equal(0, commandCount);
			Assert.Equal(0, clickCount);

			FlyoutBase.SetMenu(button, null);
			((IButtonController)button).SendClicked();
			Assert.Equal(1, commandCount);
			Assert.Equal(1, clickCount);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void MenuItemsExecuteTheirOwnCommands(bool imageButton)
		{
			var button = CreateButton(imageButton);
			var buttonExecuted = false;
			var menuExecuted = false;
			button.SetValue(Button.CommandProperty, new Command(() => buttonExecuted = true));
			var item = new MenuFlyoutItem { Command = new Command(() => menuExecuted = true) };
			FlyoutBase.SetMenu(button, new MenuFlyout { item });

			((IMenuElement)item).Clicked();

			Assert.True(menuExecuted);
			Assert.False(buttonExecuted);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void MenuPreservesCommandCanExecuteAndExplicitIsEnabled(bool imageButton)
		{
			var button = CreateButton(imageButton);
			var canExecute = false;
			var command = new Command(() => { }, () => canExecute);
			button.SetValue(Button.CommandProperty, command);
			FlyoutBase.SetMenu(button, new MenuFlyout());
			Assert.False(button.IsEnabled);

			canExecute = true;
			command.ChangeCanExecute();
			Assert.True(button.IsEnabled);

			button.IsEnabled = false;
			Assert.False(button.IsEnabled);
		}

		[Fact]
		public void MenuRejectsNonButtonTargets()
		{
			Assert.Throws<ArgumentException>(() => FlyoutBase.SetMenu(new Label(), new MenuFlyout()));
		}

		static View CreateButton(bool imageButton) => imageButton ? new ImageButton() : new Button();
	}
}
