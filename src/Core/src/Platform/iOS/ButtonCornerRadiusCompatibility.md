# Button corner-radius compatibility on iOS and Mac Catalyst

`Button` and `ImageButton` now refresh an explicitly set `CornerRadius` when their
native size changes, so an oversized radius stays clamped to the current bounds.
This can dispatch custom `CornerRadius` mappings without a property change.

To keep mapper dispatch property-driven, set this switch during startup, before
creating button handlers:

```csharp
AppContext.SetSwitch("Microsoft.Maui.DisableAppleButtonCornerRadiusResizeMapping", true);
```

With the switch enabled, resizing alone does not refresh the radius. Oversized
radii may remain at a previous value until the next property update.
