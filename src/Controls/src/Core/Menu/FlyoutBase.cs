#nullable disable
using System;

namespace Microsoft.Maui.Controls
{
	public abstract class FlyoutBase : Element, IFlyout
	{
		/// <summary>Bindable property for the attached primary-action <c>Menu</c> property.</summary>
		public static readonly BindableProperty MenuProperty = BindableProperty.CreateAttached(
			"Menu", typeof(MenuFlyout), typeof(FlyoutBase), null,
			validateValue: (bindable, value) => bindable is Button || bindable is ImageButton
				? true
				: throw new ArgumentException("Primary-action menus are supported only on Button and ImageButton.", nameof(bindable)),
			propertyChanged: (bindable, oldValue, newValue) => bindable.AddRemoveLogicalChildren(oldValue, newValue));

		/// <summary>Sets the menu opened by a <see cref="Button"/> or <see cref="ImageButton"/> primary action.</summary>
		/// <remarks>
		/// A non-null menu replaces Clicked and Command execution. Setting null restores the normal action.
		/// The button's IsEnabled and Command.CanExecute restrictions still apply.
		/// </remarks>
		/// <param name="bindable">The button.</param>
		/// <param name="value">The menu, or null to restore the normal action.</param>
		public static void SetMenu(BindableObject bindable, MenuFlyout value) => bindable.SetValue(MenuProperty, value);

		/// <summary>Gets the primary-action menu of a <see cref="Button"/> or <see cref="ImageButton"/>.</summary>
		/// <param name="bindable">The button.</param>
		/// <returns>The menu, or null when the button has its normal action.</returns>
		public static MenuFlyout GetMenu(BindableObject bindable) => (MenuFlyout)bindable.GetValue(MenuProperty);

		/// <summary>Bindable property for attached property <c>ContextFlyout</c>.</summary>
		public static readonly BindableProperty ContextFlyoutProperty = BindableProperty.CreateAttached("ContextFlyout", typeof(FlyoutBase), typeof(FlyoutBase), null,
			propertyChanged: (bo, oldV, newV) =>
			{
				bo.AddRemoveLogicalChildren(oldV, newV);
			});

		public static void SetContextFlyout(BindableObject b, FlyoutBase value)
		{
			b.SetValue(ContextFlyoutProperty, value);
		}

		public static FlyoutBase GetContextFlyout(BindableObject b)
		{
			return (FlyoutBase)b.GetValue(ContextFlyoutProperty);
		}
	}
}
