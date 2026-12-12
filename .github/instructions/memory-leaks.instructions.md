---
description: "Rules for subscriptions, observer registrations and weak collections that prevent leaks and unbounded accumulation"
applyTo:
  - "src/Core/src/**"
  - "src/Controls/src/**"
  - "src/Essentials/src/**"
---

# Avoiding memory leaks and accumulation

A leak is not only a page or view that is never collected. A long-lived object that gains a
small record on every navigation, rebind or item switch is a leak too, even when every page
is collected. Two such bugs in the `--sample-content` template were invisible to
"is the page collected?" tests and only showed up as linear growth across 100 navigations:

- Shared `FontImageSource` instances in app resources accumulated dead `WeakEventManager`
  records, one per consumer, because dead entries were only removed when the event was raised
  or a handler was removed (fixed in #41472).
- The Android `ShellItemHandler`, which is reused across Shell items, appended an appearance
  observer registration on every item switch without removing the previous one (fixed in
  #41544).

## Lifetimes

- Before subscribing, registering or caching, identify which object lives longer. When the
  publisher outlives the subscriber (application resources, `Application`, `Window`, `Shell`,
  static or singleton services, shared styles, images, commands and collections), the
  subscriber must either unsubscribe on a path that always runs or subscribe weakly.
- Do not assume that anything on the publisher's side is short-lived: resources, styles and
  image sources are commonly shared across every page in an app.

## Weak subscriptions still need cleanup

- A weak reference prevents the target from being kept alive, but the record that holds the
  weak reference stays until something removes it. Every collection of weak entries
  (`WeakReference`, `WeakEventManager` subscriptions, `Weak*Proxy` lists) must remove dead
  entries on a path that runs while the collection grows, not only when the event is raised
  or a subscriber is removed. Prune on add, amortized (for example, when the count reaches a
  threshold proportional to the live entries), so that rarely raised events stay bounded.
- Using `WeakEventManager`, `ConditionalWeakTable` or a weak proxy does not prove that code
  cannot accumulate. Check what removes the bookkeeping entries.
- Prefer `ConditionalWeakTable` for per-object side data. Its entries go away with the key.

## Registrations must be idempotent

- A method that registers `this` with another object (`Add*Observer`, `Register*`, event
  `+=`, `Add*Listener`) must not create a second registration when it runs again. Remove the
  previous registration first, or skip if it already exists. Track which object holds the
  registration (for example, a `_registeredShell` field) so that it can be removed even after
  the parent or virtual view changes.
- Handlers can be reused. `SetVirtualView` on a handler that already has a virtual view does
  not run `DisconnectHandler`, so cleanup that only lives in `DisconnectHandler` is skipped.
  Anything registered in `ConnectHandler`, a mapper or a switch method must be undone before
  it is registered again for the new virtual view.
- Removal APIs that remove only the first match (`List<T>.Remove`) hide duplicate
  registrations until they accumulate. If duplicates are valid, as with Shell appearance
  observers registered with several pivots, make each caller remove exactly what it added.

## Teardown paths

- Pair every subscription with an unsubscription on a path that always runs: element removal,
  `DisconnectHandler`, handler change or `Unloaded`. Check navigation, item switching,
  recycling, re-parenting and a changed `BindingContext` as well as page removal.
- On Android, clear listeners you set on platform views (`SetOnXxxListener(null)`) and do not
  call `Dispose` on platform peers the GC bridge owns. On iOS, avoid strong cycles between
  handlers, `NSObject` delegates and closures; prefer static callbacks and weak references.

## Testing

- For leaks of a whole object, use the `WeakReference` pattern described in
  `.github/copilot-instructions.md` (non-inlined creation helper and `GC.KeepAlive` on the
  long-lived source after the assertions).
- For accumulation, repeat the operation (navigate, switch item, rebind) many times and
  assert that the number of subscriptions, registrations or cache entries stays bounded. A
  single-cycle collection test cannot catch accumulation.
- Verify that the test fails without the fix.
