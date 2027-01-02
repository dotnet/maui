#nullable disable
using System;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	public abstract class FlyoutBase : Element, IFlyout
	{
		/// <summary>Bindable property for the attached primary-action <c>Menu</c> property.</summary>
		[BindableProperty<MenuFlyout>]
		public static readonly BindableProperty MenuProperty = BindableProperty<MenuFlyout>.CreateCompatible(
			"Menu", typeof(FlyoutBase), null,
			validateValue: (bindable, value) => bindable is Button || bindable is ImageButton
				? true
				: throw new ArgumentException("Primary-action menus are supported only on Button and ImageButton.", nameof(bindable)),
			propertyChanged: (bindable, oldValue, newValue) =>
				UpdateLogicalChildren(bindable, oldValue, newValue, GetContextFlyout(bindable)));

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
		/// <remarks>Use <see cref="ShowContextFlyout"/> to request programmatic presentation on supported platforms.</remarks>
		[BindableProperty<FlyoutBase>]
		public static readonly BindableProperty ContextFlyoutProperty = BindableProperty<FlyoutBase>.CreateCompatible("ContextFlyout", typeof(FlyoutBase), null,
			propertyChanged: (bo, oldV, newV) =>
			{
				UpdateLogicalChildren(bo, oldV, newV, bo is Button or ImageButton ? GetMenu(bo) : null);
			});

		static void UpdateLogicalChildren(BindableObject owner, object oldValue, object newValue, FlyoutBase otherMenu)
		{
			owner.AddRemoveLogicalChildren(
				ReferenceEquals(oldValue, otherMenu) ? null : oldValue,
				ReferenceEquals(newValue, otherMenu) ? null : newValue);
		}

		/// <summary>Sets the context menu that is shown for an element.</summary>
		/// <param name="b">The element that shows the context menu.</param>
		/// <param name="value">The <see cref="MenuFlyout"/> to show, or <see langword="null"/> to remove the context menu.</param>
		/// <remarks>
		/// <para>
		/// The menu opens with the platform's context menu gesture: a long press on iOS and Android, a secondary
		/// (right) click on Mac Catalyst, Windows and Android with a mouse, Shift+F10 or the menu key on Windows,
		/// and holding Enter or the D-pad center on a focused control on Android.
		/// Its items are read every time it opens, so bindings, <see cref="MenuItem.IsEnabled"/> and commands that
		/// can't execute are always reflected. Elements without a context menu aren't affected.
		/// </para>
		/// <para>
		/// A long press is shared with other behavior the way each platform shares it. On iOS the context menu
		/// takes the long press over, including from a <see cref="LongPressGestureRecognizer"/>. On Android the
		/// pressed view's own long-press handler comes first (a <see cref="LongPressGestureRecognizer"/> or
		/// <see cref="DragGestureRecognizer"/> on it), then the context menu, which comes before tooltips, and the
		/// menus of the element's ancestors are added after its own, like native Android context menus.
		/// Reordering a <see cref="CollectionView"/> keeps its long press on both. The menu still opens with a
		/// secondary click or the keyboard.
		/// </para>
		/// <para>
		/// Text inputs (<see cref="Entry"/>, <see cref="Editor"/>, <see cref="SearchBar"/>) keep their own text
		/// selection, like in native apps: the items of their context menu, or of an ancestor's, are added to the
		/// system's text menus instead. That is the edit menu on iOS and Mac Catalyst (iOS 16 and later; on earlier
		/// versions the context menu opens on long press), and the selection toolbar and the context menu of a
		/// secondary click on Android.
		/// </para>
		/// <para>
		/// The menu is the platform's own context menu, so it has the platform's limitations:
		/// <list type="bullet">
		/// <item><description>Android: items have no icons, as native Android context menus don't show them, so
		/// <see cref="MenuItem.IconImageSource"/> is ignored. The menu opens where the element was pressed (at the
		/// center of a focused control for the keyboard) on Android 7.0 and later, and as a dialog on earlier
		/// versions and when opened by an accessibility service like TalkBack. Separators are drawn as dividers on
		/// Android 9.0 and later.</description></item>
		/// <item><description>Android text toolbars: the items show as plain text actions, without icons, dividers
		/// or nested sub menus.</description></item>
		/// <item><description>iOS and Mac Catalyst: icons can be file or font images
		/// (<see cref="FileImageSource"/>, <see cref="FontImageSource"/>); other image sources aren't shown.</description></item>
		/// <item><description>Enabled <see cref="MenuItem.IsDestructive"/> items are shown in red on iOS and Mac
		/// Catalyst. Android and Windows menus have no destructive style, so they are shown like other items.</description></item>
		/// </list>
		/// </para>
		/// <para>
		/// Set the <c>MauiEnableMobileContextFlyouts</c> MSBuild property to <see langword="false"/> to turn off
		/// context menus on iOS and Android and the text menu items on iOS, Mac Catalyst and Android.
		/// </para>
		/// <para>
		/// If an Android view handles confirm keys itself, use
		/// <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsAndroidContextFlyoutKeyTrackingEnabled", false)</c>
		/// at app startup to disable MAUI's held-key tracking. Native long clicks, touch, pointer, accessibility and
		/// text menu actions are unaffected.
		/// </para>
		/// </remarks>
		public static void SetContextFlyout(BindableObject b, FlyoutBase value)
		{
			b.SetValue((BindableProperty<FlyoutBase>)ContextFlyoutProperty, value);
		}

		/// <summary>Gets the context menu that is shown for an element.</summary>
		/// <param name="b">The element to get the context menu of.</param>
		/// <returns>The context menu, or <see langword="null"/> when the element doesn't have one.</returns>
		public static FlyoutBase GetContextFlyout(BindableObject b)
		{
			return b.GetValue((BindableProperty<FlyoutBase>)ContextFlyoutProperty);
		}

#nullable enable
		/// <summary>
		/// Requests presentation of the context flyout attached to <paramref name="target"/>.
		/// </summary>
		/// <param name="target">The loaded view to which a nonempty menu flyout is attached.</param>
		/// <remarks>
		/// Call this method on the target's UI thread. Supported on Android, Windows,
		/// iOS 15 and later, and Mac Catalyst 15 and later, subject to the application's MAUI platform minimums,
		/// using a native PopupMenu on Android,
		/// the attached WinUI menu flyout on Windows, and a native menu on iOS and Mac Catalyst 17.4 and later.
		/// Earlier supported Apple versions use a custom popover with submenus displayed as navigable pages.
		/// Existing long-press and right-click presentation is unchanged.
		/// Requests made while the programmatic menu is open are ignored.
		/// Android anchors the popup to the native target without registering a long-press listener.
		/// Returning from this method does not guarantee that the menu is visible.
		/// </remarks>
		/// <exception cref="ArgumentNullException"><paramref name="target"/> is null.</exception>
		/// <exception cref="InvalidOperationException">
		/// The call is off the UI thread, the view is not ready for interaction, or a nonempty menu flyout is not attached.
		/// </exception>
		/// <exception cref="PlatformNotSupportedException">The platform or OS version does not support presentation.</exception>
		public static void ShowContextFlyout(VisualElement target)
		{
			if (target is null)
				throw new ArgumentNullException(nameof(target));

			if (target.Dispatcher.IsDispatchRequired)
				throw new InvalidOperationException("Context flyouts must be presented on the target's UI thread.");

			if (GetContextFlyout(target) is not MenuFlyout { Count: > 0 })
				throw new InvalidOperationException("A nonempty MenuFlyout must be attached to the target.");

			if (!target.IsEnabled || target.InputTransparent || !target.IsVisible)
				throw new InvalidOperationException("The context-flyout target must be visible, enabled, and accept input.");

			var handler = target.Handler;
			if (handler?.PlatformView is null || handler.VirtualView != target)
				throw new InvalidOperationException("The context-flyout target must have a connected handler.");

			handler.Invoke(ViewHandler.ShowContextFlyoutCommandKey);
		}
	}
}
