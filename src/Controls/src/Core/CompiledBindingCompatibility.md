# Breaking change: compiled bindings can share property-change handlers

Compiled bindings that observe the same `INotifyPropertyChanged` instance can share a `PropertyChanged` handler. These bindings update together at the shared handler's position in the event invocation list. An application handler registered between two bindings can therefore run after both, rather than between their updates.

A binding added by an earlier handler can also join an existing shared handler before it runs. The new binding can then evaluate both on initial attachment and later in the same notification. A binding added while the shared handler itself is running does not receive that notification.

If your app depends on the previous handler order or on new bindings waiting for the next notification, set this switch at startup, before creating and applying compiled bindings:

```csharp
AppContext.SetSwitch("Microsoft.Maui.Controls.DisableCompiledBindingPropertyChangedHandlerSharing", true);
```

With the switch enabled, each compiled binding listener registers its own `PropertyChanged` handler.
