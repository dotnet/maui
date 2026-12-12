# .NET 12 breaking change: source-generated XAML event triggers

When the XAML source generator can resolve an `EventTrigger` target and generate
its event subscription, it now creates the trigger with `EventTrigger.Create`
instead of the parameterless constructor. Existing XAML can pick up this
behavior on upgrade without any changes to the XAML.

- Actions receive the element the trigger is attached to. If a `ContentView`
  forwards an inner button's event, actions receive the `ContentView` rather
  than the button.
- Setting `Event` on a generated trigger throws even before it is attached.
  For example, code can no longer change `Clicked` to `Pressed` on a trigger
  retrieved from an unapplied keyed style.
- A generated trigger can attach only to its inferred target type or a derived
  type. For example, adding a generated `Button` trigger to an `ImageButton`
  throws even when both controls expose the named event.

To keep the previous behavior, configure a parameterless `EventTrigger` in
code, or use the runtime inflator for the affected XAML item:

```xml
<MauiXaml Update="Page.xaml" Inflator="Runtime" />
```

Both alternatives use reflection and require the event metadata to be
available at runtime.
