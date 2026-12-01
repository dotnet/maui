# Android CollectionView and CarouselView item recycling

Android `CollectionView` and `CarouselView` now keep templated item views
parented while they are in the MAUI recycled view pool. A reused view can
receive a different item without raising `ChildRemoved` or `ChildAdded`.

To restore the previous events (`ChildRemoved` during recycling and `ChildAdded`
after rebinding), set this switch before either control's handler is created,
for example in `MauiProgram.CreateMauiApp`:

```csharp
AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.UseLegacyAndroidItemViewLifecycle", true);
```

To migrate to the new behavior, move per-item subscription changes to the
templated view's `BindingContextChanged` handler: unsubscribe from the
previous item before subscribing to the new one. Use the child events only
to track logical attachment and removal. Custom native pools keep the legacy
behavior.

The MAUI pool releases its retained views on a full data-set reset or when
indexed removals empty the source.
