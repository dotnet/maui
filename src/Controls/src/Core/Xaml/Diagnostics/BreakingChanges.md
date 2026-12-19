# XAML Hot Reload diagnostics breaking changes

## `UpdateRequested` no longer keeps subscribers alive by default

Previously, `HotReloadDiagnostics.UpdateRequested` held its subscribers until they
unsubscribed. It now holds handler targets weakly to avoid keeping otherwise
unreachable subscribers alive. An inline capturing lambda can stop receiving
requests after garbage collection even when its diagnostics overlay is still
alive. Handlers without a delegate target are unaffected.

To migrate, store the capturing delegate in a field on the object that owns the
subscription, and unsubscribe when that object no longer needs updates. If you
can't change the subscribing code, set
`Microsoft.Maui.RuntimeFeature.UseStrongHotReloadUpdateRequestedSubscriptions`
to `true` in the app's runtime configuration or with `AppContext.SetSwitch`
before the code subscribes. This restores strong retention for new subscriptions;
they must be explicitly removed to release their targets.
