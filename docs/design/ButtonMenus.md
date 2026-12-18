# Primary-action button menus

`FlyoutBase.Menu` attaches a `MenuFlyout` to a `Button` or `ImageButton`.
Activating the button opens the menu instead of executing the button's
`Command` or raising `Clicked`. Clear the property to restore the normal action.
`Pressed` and `Released` retain their existing semantics; the button's explicit
`IsEnabled` and `Command.CanExecute` restrictions still apply.

```xml
<Button Text="Export">
    <FlyoutBase.Menu>
        <MenuFlyout>
            <MenuFlyoutItem Text="PDF" Command="{Binding ExportPdfCommand}" />
            <MenuFlyoutSeparator />
            <MenuFlyoutSubItem Text="Other formats">
                <MenuFlyoutItem Text="Text" Command="{Binding ExportTextCommand}" />
            </MenuFlyoutSubItem>
        </MenuFlyout>
    </FlyoutBase.Menu>
</Button>
```

In C#, use `FlyoutBase.SetMenu(button, menu)` and
`FlyoutBase.SetMenu(button, null)`. The menu belongs to the button's logical tree
and inherits its binding context, including nested items. A menu instance should
have one owner; use separate instances for separate buttons.

This is not `ContextFlyout`: that property remains a separate secondary
(right-click/long-press) action. This API does not provide split-button behavior
or an automatic arrow indicator. For an `ImageButton`, supply an accessible
description as usual.

## Platform presentation

| Platform | Presentation |
| --- | --- |
| iOS / Mac Catalyst | `UIButton.Menu`, with `ShowsMenuAsPrimaryAction`; fresh deferred menu contents on each opening |
| Android | Anchored AppCompat `PopupMenu`; separators become native menu groups |
| Windows | Native `Button.Flyout`, using the existing `MenuFlyout` handlers |

Native activation provides touch, mouse, keyboard and accessibility activation.
Android accessibility nodes additionally expose `CanOpenPopup`. Platform menu
navigation and dismissal remain native. Disabled items and submenus cannot be
selected. Item icons use the platform's existing image support; Apple menus
support file and font images, matching the existing menu conversion.
On Android, an unavailable optional icon is logged and the menu remains usable
without that icon. Dismissal or teardown cancels any pending icon loads.

Menu items execute their own commands. Changes made between openings are
reflected the next time the menu opens. Apple and Android resolve a snapshot
on opening; changing a menu while it is visible is not a portable live-update
contract. On Android, a stale snapshot item does not dispatch if it has been
removed or if the button, item, or one of its parent submenus is now disabled.
Clearing/replacing the menu or disconnecting the button tears down
its presentation; clearing restores any pre-existing native button menu/flyout.

## Handler contract

`IButton.Menu` defaults to `null` to preserve existing custom implementations.
Both button handlers map it via `MapMenu`; property updates use the normal
handler mapper path. Custom handlers implementing primary-action menus must
not also dispatch `IButton.Clicked()` for the menu-opening activation.

On Apple platforms, primary menus are rebuilt from the virtual menu on each
opening so every action is guarded against a disabled button, a disabled item
or a replaced menu. A registered submenu handler deriving from
`MenuFlyoutSubItemHandler` can customize the submenu by overriding
`CreatePlatformElement()`; the guarded children are its base children. Native
menus from other `IMenuFlyoutSubItemHandler` implementations are not reused by
primary menus, because their actions would bypass those guards.
