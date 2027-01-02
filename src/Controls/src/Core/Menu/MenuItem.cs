#nullable disable
using System;
using System.Collections.Generic;
using System.Windows.Input;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.StyleSheets;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>Class that presents a menu item and associates it with a command.</summary>
#if WINDOWS
	[WinRT.GeneratedBindableCustomProperty(new[] { nameof(Text), nameof(IconImageSource) }, new Type[] { })]
#endif
	public partial class MenuItem : BaseMenuItem, IMenuItemController, ICommandElement, IMenuElement, IPropertyPropagationController
	{
		/// <summary>Bindable property for <see cref="Command"/>.</summary>
		[BindableProperty<ICommand>]
		public static readonly BindableProperty CommandProperty;

		/// <summary>Bindable property for <see cref="CommandParameter"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty CommandParameterProperty;

		static MenuItem()
		{
			CommandParameterProperty = BindableProperty<object>.CreateCompatible(
				nameof(CommandParameter), typeof(MenuItem), null,
				propertyChanged: CommandElement.OnCommandParameterChanged);

			CommandProperty = BindableProperty<ICommand>.CreateCompatible(
				nameof(Command), typeof(MenuItem), null,
				propertyChanging: CommandElement.OnCommandChanging,
				propertyChanged: CommandElement.OnCommandChanged);

			// Register dependency: Command depends on CommandParameter for CanExecute evaluation
			// See https://github.com/dotnet/maui/issues/31939
			CommandProperty.DependsOn(CommandParameterProperty);
		}

		/// <summary>Bindable property for <see cref="IsDestructive"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsDestructiveProperty = BindableProperty<bool>.CreateCompatible(nameof(IsDestructive), typeof(MenuItem), false);

		/// <summary>Bindable property for <see cref="IconImageSource"/>.</summary>
		[BindableProperty<ImageSource>]
		public static readonly BindableProperty IconImageSourceProperty = BindableProperty<ImageSource>.CreateCompatible(nameof(IconImageSource), typeof(MenuItem), default(ImageSource),
			propertyChanged: (bindable, oldValue, newValue) =>
			{
				((MenuItem)bindable).AddRemoveLogicalChildren(oldValue, newValue);
				OnImageSourceChanged(bindable, oldValue, newValue);
			}
		);

		/// <summary>Bindable property for <see cref="IsEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsEnabledProperty = BindableProperty<bool>.CreateCompatible(
			nameof(IsEnabled), typeof(MenuItem), true,
			propertyChanged: OnIsEnabledPropertyChanged, coerceValue: CoerceIsEnabledProperty);

		/// <summary>Bindable property for <see cref="Text"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty TextProperty = BindableProperty<string>.CreateCompatible(nameof(Text), typeof(MenuItem), null,
			propertyChanged: (bindable, oldValue, newValue) => MenuBar.UpdateWindowMenuBar((Element)bindable));

		bool _isEnabledExplicit = (bool)IsEnabledProperty.DefaultValue;

		/// <summary>Intitializes a new <see cref="Microsoft.Maui.Controls.MenuItem"/> instance.</summary>
		public MenuItem()
		{
		}

		/// <summary>Gets or sets the command that is run when the menu is clicked. This is a bindable property.</summary>
		public ICommand Command
		{
			get => GetValue((BindableProperty<ICommand>)CommandProperty);
			set => SetValue((BindableProperty<ICommand>)CommandProperty, value);
		}

		/// <summary>Gets or sets the parameter that is passed to the command. This is a bindable property.</summary>
		public object CommandParameter
		{
			get => GetValue(CommandParameterProperty);
			set => SetValue(CommandParameterProperty, value);
		}

		/// <summary>Gets or sets the image displayed for the menu item. This is a bindable property.</summary>
		/// <remarks>
		/// In a context menu (<see cref="FlyoutBase.SetContextFlyout(BindableObject, FlyoutBase)"/>) the image isn't
		/// shown on Android, like in native Android context menus, and on iOS and Mac Catalyst only file and font
		/// images are shown.
		/// </remarks>
		public ImageSource IconImageSource
		{
			get => GetValue((BindableProperty<ImageSource>)IconImageSourceProperty);
			set => SetValue((BindableProperty<ImageSource>)IconImageSourceProperty, value);
		}

		/// <summary>Gets or sets a value that indicates whether the menu item performs a destructive action, such as removing its associated UI element.</summary>
		/// <remarks>
		/// Destructive items use the platform's destructive style where one exists. On iOS and Mac Catalyst, a
		/// <see cref="MenuFlyoutItem"/> is marked as destructive in its native menu, and context menus show it in
		/// red while it is enabled. A <see cref="MenuFlyoutSubItem"/> doesn't use it. Android and Windows menus have
		/// no destructive style, so the item is shown like any other.
		/// </remarks>
		public bool IsDestructive
		{
			get => GetValue((BindableProperty<bool>)IsDestructiveProperty);
			set => SetValue((BindableProperty<bool>)IsDestructiveProperty, value);
		}

		/// <summary>The text of the menu item. This is a bindable property.</summary>
		public string Text
		{
			get => GetValue((BindableProperty<string>)TextProperty);
			set => SetValue((BindableProperty<string>)TextProperty, value);
		}

		/// <summary>For internal use by the Microsoft.Maui.Controls platform. This is a bindable property.</summary>
		public bool IsEnabled
		{
			get => GetValue((BindableProperty<bool>)IsEnabledProperty);
			set => SetValue((BindableProperty<bool>)IsEnabledProperty, value);
		}

		public event EventHandler Clicked;

		protected virtual void OnClicked() => Clicked?.Invoke(this, EventArgs.Empty);

		void IMenuItemController.Activate()
		{
			if (IsEnabled)
				Command?.Execute(CommandParameter);

			OnClicked();
		}

		void ICommandElement.CanExecuteChanged(object sender, EventArgs e) =>
			this.RefreshPropertyValue(IsEnabledProperty, _isEnabledExplicit);

		static bool CoerceIsEnabledProperty(BindableObject bindable, bool value)
		{
			if (bindable is not MenuItem menuItem)
			{
				return false;
			}

			menuItem._isEnabledExplicit = value;

			if (!menuItem._isEnabledExplicit)
			{
				// No need to check GetCanExecute or the Parent's state
				return false;
			}

			var canExecute = CommandElement.GetCanExecute(menuItem, CommandProperty);
			if (!canExecute)
			{
				return false;
			}

			// IsEnabled is not explicitly set to false, and the command can be
			// executed. The only thing left to verify is Parent.IsEnabled
			if (menuItem.Parent is MenuItem parentMenuItem && !parentMenuItem.IsEnabled)
			{
				return false;
			}

			return true;
		}

		IImageSource IImageSourcePart.Source => this.IconImageSource;

		bool IImageSourcePart.IsAnimationPlaying => false;

		Color ITextStyle.TextColor => null;

		Font ITextStyle.Font => Font.Default;

		double ITextStyle.CharacterSpacing => 0;

		void IMenuElement.Clicked()
		{
			((IMenuItemController)this).Activate();
		}

		void IImageSourcePart.UpdateIsLoading(bool isLoading)
		{
		}

		void IPropertyPropagationController.PropagatePropertyChanged(string propertyName)
		{
			if (propertyName == null || propertyName == IsEnabledProperty.PropertyName)
				this.RefreshPropertyValue(IsEnabledProperty, _isEnabledExplicit);

			PropertyPropagationExtensions.PropagatePropertyChanged(propertyName, this, ((IVisualTreeElement)this).GetVisualChildren());
		}

		static void OnIsEnabledPropertyChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			if (bindable is not MenuItem || bindable is not IPropertyPropagationController ppc)
			{
				return;
			}

			ppc.PropagatePropertyChanged(IsEnabledProperty.PropertyName);
		}

		static void OnImageSourceChanged(BindableObject bindable, object oldvalue, object newValue)
		{
			var menuItem = (MenuItem)bindable;

			if (oldvalue is ImageSource oldImageSource)
				oldImageSource.SourceChanged -= menuItem.OnImageSourceSourceChanged;

			if (newValue is ImageSource newImageSource)
				newImageSource.SourceChanged += menuItem.OnImageSourceSourceChanged;

			menuItem.Handler?.UpdateValue(nameof(IMenuElement.Source));
		}

		void OnImageSourceSourceChanged(object sender, EventArgs e)
		{
			OnPropertyChanged(IconImageSourceProperty.PropertyName);
			Handler?.UpdateValue(nameof(IMenuElement.Source));
		}

		WeakCommandSubscription ICommandElement.CleanupTracker
		{
			get;
			set;
		}
	}
}
