---
applyTo:
  - "**/*.Android.cs"
  - "**/Android/**/*.cs"
  - "**/Platforms/Android/**/*.cs"
  - "**/Platform/Android/**/*.cs"
  - "**/AndroidNative/**"
  - "eng/init.gradle"
  - "eng/ingest-maven-deps.sh"
---

# Android Platform Development Guidelines

Guidance for Android handler implementations and platform code.

## Common Build Issues

### View Namespace Collision

**Problem:** Both MAUI and Android have a `View` type, causing ambiguous reference errors when implementing Android listeners or using Android View APIs.

**Namespace collision between:**
- `Microsoft.Maui.Controls.View` (MAUI's View type)
- `Android.Views.View` (Android's native View type)

**Common symptoms:**
```
error CS0234: The type or namespace name 'Views' does not exist in the namespace 'Android'
error CS0104: 'View' is an ambiguous reference between 'Microsoft.Maui.Controls.View' and 'Android.Views.View'
```

**When this occurs:**
- Implementing Android listeners: `IOnLayoutChangeListener`, `IOnClickListener`, `IOnTouchListener`
- Using Android View APIs directly
- Working with RecyclerView, ViewGroup, or Android layout classes
- Accessing Android view properties or methods

**Solution: Use type aliases**

Add type alias at the top of the file:

```csharp
using AView = Android.Views.View;
```

Then use the alias throughout the file:

```csharp
class LayoutChangeListener : Java.Lang.Object, AView.IOnLayoutChangeListener
{
    public void OnLayoutChange(AView v, int left, int top, int right, int bottom, 
                               int oldLeft, int oldTop, int oldRight, int oldBottom)
    {
        // Use AView to unambiguously refer to Android.Views.View
    }
}
```

**Common type aliases used in MAUI Android code:**

| Alias | Full Type | When to Use |
|-------|-----------|-------------|
| `AView` | `Android.Views.View` | View APIs, listeners |
| `AColor` | `Android.Graphics.Color` | vs `Microsoft.Maui.Graphics.Color` |
| `ALayoutParams` | `Android.Views.ViewGroup.LayoutParams` | Layout parameters |
| `AContext` | `Android.Content.Context` | vs `Microsoft.Maui.ApplicationModel.Context` (rare) |

**Alternative: Use global:: qualifier**

If type alias would conflict with existing code:

```csharp
class MyListener : Java.Lang.Object, global::Android.Views.View.IOnLayoutChangeListener
{
    public void OnLayoutChange(global::Android.Views.View v, ...)
    {
        // Explicit namespace qualification
    }
}
```

## Android Handler Best Practices

### Lifecycle Management

When implementing Android listeners/callbacks in handlers:

1. **Register in ConnectHandler:**
```csharp
protected override void ConnectHandler(RecyclerView platformView)
{
    base.ConnectHandler(platformView);
    _listener = new MyListener(this);
    platformView.AddSomeListener(_listener);
}
```

2. **Unregister in DisconnectHandler:**
```csharp
protected override void DisconnectHandler(RecyclerView platformView)
{
    if (_listener != null)
    {
        platformView.RemoveSomeListener(_listener);
        _listener?.Dispose();
        _listener = null;
    }
    base.DisconnectHandler(platformView);
}
```

3. **Dispose Java.Lang.Object instances you create** (listeners, callbacks); never dispose the platform view or Android-owned objects

### Thread Safety

- Android View APIs are **UI-thread-only**
- Handler methods are called on UI thread by default
- If accessing from background thread, use `platformView.Post(() => { })`

## Java peers and JNI cost

Each Java peer costs a JNI global ref, a registry entry, GC handles and GC-bridge work. No GC runs early in startup (dotnet/android's `StartupNoGCRegion`),
so throwaway peers stay registered for seconds. Each navigation in the sample app churned about
3,000 peers, mostly from these patterns
([measuring](../../docs/design/MeasuringAllocations.md)):

- **No per-view C# event subscription for framework-wide concerns.** `FocusChange +=`, `Touch +=`,
  `KeyPress +=` create a Java `I*ListenerImplementor` per view. Use one listener per window
  (`ViewTreeObserver.GlobalFocusChange`, #41202) or subscribe only where needed. A
  shared `SetOn*Listener` would clash with user listeners (one per view).
- **Don't `-=` what you never `+=`**: it still allocates. Track a bool (`_touchHandlerAdded`, #41181).
- **Read primitives, not boxed Java values.** `ValueAnimator.AnimatedValue` creates a
  `Java.Lang.Float` per frame; use `AnimatedFraction` for 0..1 animators. `FindViewWithTag(string)`
  creates a `Java.Lang.String` and walks the tree; keep a reference (#41185).
- **No `Rect`, `RectF`, `Paint`, `Matrix`, `Path` or `FontMetricsInt` per layout or draw.** Reuse
  a field, share immutable defaults process-wide, or make one call to a `PlatformInterop.java`
  helper (#41182, #41185).

  ```csharp
  // Don't: a Rect peer per layout pass
  ClipBounds = new ARect(0, 0, Width, Height);
  // Do: one JNI call, no peer
  PlatformInterop.SetClipBounds(this, 0, 0, r - l, b - t);
  ```

- **Cache lookups that change only on configuration changes.** `DeviceDisplay.MainDisplayInfo`
  cost about 4 peers and 8 JNI calls per read, and a toolkit read it in measure. Cache the
  `Display` and configuration-dependent values (size, density, orientation), invalidated from
  `IComponentCallbacks.OnConfigurationChanged`; keep rotation and refresh rate live, since they
  can change without a configuration change (#41182).
- **Dispose animators and listeners at animation end**, one listener for both callbacks (#41185).
- **Guard with a device test** counting
  `Java.Interop.JniEnvironment.Runtime.ValueManager.GetSurfacedPeers().Count` (#41182).

## Quick Reference

| Issue | Solution |
|-------|----------|
| View ambiguous reference | Add `using AView = Android.Views.View;` |
| Color ambiguous reference | Add `using AColor = Android.Graphics.Color;` |
| Listener not working | Check lifecycle (register/unregister) |
| Memory leak | Unregister listeners; dispose Java objects you created |
| Threading error | Use `platformView.Post()` for UI thread |
| Gradle 401 / Maven dependency failure | Run `./eng/ingest-maven-deps.sh` — see `copilot-instructions.md` |

## Gradle / Maven Dependency Failures

CI uses CFSClean which blocks Maven Central. All deps go through the `dotnet-public-maven` Azure Artifacts feed. If a new package hasn't been ingested, CI fails with `XAGRDL0000` / 401. Run `./eng/ingest-maven-deps.sh` locally to fix. Do NOT upgrade Gradle past 8.x (`dotnet/android#10738`).
