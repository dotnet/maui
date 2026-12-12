# Enhanced CSS

Enhanced CSS adds common web CSS features to MAUI stylesheets: custom properties, `@media`,
`@import`, pseudo-classes, attribute selectors, units, `calc()`, `!important`, shorthands and
a cascade that follows source order. It changes how some existing stylesheets apply, so it is
opt-in:

```xml
<PropertyGroup>
  <MauiEnhancedCssEnabled>true</MauiEnhancedCssEnabled>
</PropertyGroup>
```

The property sets the `Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled` runtime switch
(trimmable, see [Feature Switches](FeatureSwitches.md)) and tells the XAML source generator to
compile stylesheets with the enhanced grammar (see [Compiled CSS](CompiledCss.md)). When it is
not set, CSS behaves exactly as before, and none of the features below are available.

`MauiCssEnabled=false` still disables all CSS, enhanced or not.

## Example

```css
/* app.css */
@import "theme.css";

:root {
    --primary: #0d6efd;
    --spacer: 1rem;
}

@media (prefers-color-scheme: dark) {
    :root { --primary: #6ea8fe; }
}

.btn {
    background-color: var(--primary);
    padding: calc(var(--spacer) / 2) var(--spacer);
    font: 600 1rem "Open Sans", sans-serif;
}

.btn:disabled { opacity: 0.5; }

@media (min-width: 768px) {
    .cards { -maui-orientation: horizontal; }
}
```

`src/Controls/samples/Controls.Sample` opts in and has an *Enhanced CSS* page
(`Pages/Others/EnhancedCssPage.xaml`, `Resources/Styles/EnhancedCss/*.css`) with a small
Bootstrap-like stylesheet.

## Features

| Feature | Notes |
|-|-|
| Custom properties (`--name: value`) and `var(--name, fallback)` | Declared on any selector and inherited by descendants, like in browsers. A variable is computed on the element that declares it (`var()` references inside it are resolved there). Cycles and invalid references make the declaration invalid; a `var()` that can't be resolved and has no fallback drops the declaration. |
| `@media` | Media types `all` and `screen` (`print` never matches), `not`, `only`, comma lists, and features joined by `and`: `width`, `height`, `min-width`, `max-width`, `min-height`, `max-height`, `orientation`, `prefers-color-scheme`. Unknown features never match. Conditions are evaluated against the element's `Window` size and the app theme, and re-evaluated when they change. |
| `@import "file.css"`, `@import url(file.css)` | Only in stylesheets loaded from a resource (`<StyleSheet Source="..."/>`, `StyleSheet.FromResource`), for resources of the same assembly, relative to the importing file. Imported rules come before the rules of the importing sheet. Cycles are ignored with a warning. |
| `@charset` | Ignored. Other at-rules (`@font-face`, `@supports`, `@keyframes`, ...) are skipped. |
| Pseudo-classes | `:root`, `:first-child`, `:last-child`, `:hover`, `:focus`, `:disabled`, `:enabled` and `:not(...)` with selector lists, anywhere in a selector. Values are updated when the state changes, and removed when the selector stops matching. |
| Attribute selectors | `[class~=x]`, `[class=x]` and `[id=x]`. |
| `!important` | Wins over normal declarations of any specificity. |
| Units and `calc()` | `px` (device-independent units), `rem` and `em` (16), and `calc()` with `+ - * /` and parentheses, in every part of a value (e.g. `margin: 0.5rem 1rem`). |
| Shorthands | `font: [style] [weight] size[/line-height] family` and `border: width [style] color` (`none`/`hidden` set the width to 0). |
| Keywords | `initial`, `inherit`, `unset` and `revert` (like `unset`) for every property. |
| More properties | `max-width`, `max-height`, `rotate`, `scale`, `-maui-rotate-x/y`, `-maui-scale-x/y`, `-maui-anchor-x/y`, `z-index`, `-maui-input-transparent`, `font-weight` (`bold`, `normal`, 100-900), `-maui-font-auto-scaling`, `overflow-wrap`, `-maui-max-lines`, `-maui-is-read-only`, `stroke-dasharray`, `stroke-dashoffset`, `stroke-linecap`, `stroke-linejoin`, `stroke-miterlimit`, `-maui-aspect`, `-maui-is-running`, and `gap` on stack layouts. |
| Error recovery | Like browsers, invalid rules, selectors and values are skipped instead of failing the stylesheet; a declaration without a trailing `;` is applied. The source generator reports skipped parts as `MAUIG1051` (info). |

## The cascade

For each element, the declarations of all matching rules of all stylesheets in scope are
sorted by importance, then selector specificity, then source order. Source order covers all
stylesheets in scope (application, then page, then nested elements, i.e. the nearest stylesheet
comes last) and `@media` rules in their position in the file. Each bindable property then gets
the value of the first declaration whose value can be converted, so an invalid value falls back
to the previous declaration.

Each pass replaces the values set by the previous one: when a class, state, window size or
theme change makes a rule stop matching, its values are removed (or replaced by the next value
in the cascade).

Inherited properties (`color`, `font-*`, ... the properties that are already inherited with
the default CSS support) that an element doesn't declare take the value computed for its
parent, including on elements that don't have the property (a `color` on a `StackLayout` applies
to its labels).

`:root` matches the top of the tree (the element whose parent is a `Window`, the
`Application` or nothing) and every element that declares stylesheets in its `Resources`, so
variables declared on `:root` in a page stylesheet apply to that page.

## Compatibility

Enhanced CSS keeps the priority of CSS values relative to other values: a CSS value is a
style value ranked by the specificity of its selector, exactly as with the default CSS support.
Local values, bindings, XAML styles and visual states (including implicit `Normal` states) keep
winning or losing against CSS like before.

Differences with the default CSS support, which is why it is opt-in:

- Each property gets one CSS value, chosen by importance, specificity and source order across
  all stylesheets in scope and `@media` blocks. Values of rules that stop matching are removed.
- `initial`, `inherit`, `unset` and `revert` are keywords. With the default support, `inherit`
  and `unset` are passed to the property as text (e.g. a font family named `inherit`).
- `font-weight` and the new properties above apply. With the default support they're ignored.
- At-rules, pseudo-classes, attribute selectors and a property declared twice in a rule are
  supported instead of throwing.
- A last declaration without `;` is applied instead of ignored.
- A value that can't be converted is skipped (with a warning in the log) instead of throwing.
- `font-family` takes the first family of a list, without quotes.

## Limitations

- `em` is 16, like `rem`; it isn't relative to the element's font size.
- `@import` with media conditions and nested `@media` blocks are ignored. Stylesheets created
  from a string or a reader can't import other stylesheets.
- `@media` rules don't apply to elements that aren't in a `Window`, or until the window has a size.
- A `:hover`, `:focus` or `:disabled` change restyles the element and its descendants. Rules that
  combine such a pseudo-class with a sibling combinator (`button:hover + label`) aren't updated
  until the siblings are restyled.
- When a stylesheet in scope uses sibling selectors (`+`, `~`) or `:first-child`/`:last-child`, adding or
  removing a child restyles all children of that parent.
- Selectors: no `:nth-child()`, pseudo-elements, or attribute selectors other than `class` and `id`.
- CSS inlined in XAML (`<StyleSheet>...</StyleSheet>`) that is compiled without the enhanced
  grammar (e.g. from an assembly built without `MauiEnhancedCssEnabled`) is read from the rules
  compiled with the default grammar.
