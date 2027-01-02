# Compiled CSS

The XAML source generator pre-parses CSS stylesheets at build time, so apps don't read
and tokenize CSS text when a page loads. Compilation doesn't change what a stylesheet does:
a compiled stylesheet holds the same selectors and declarations, in the same order, as the
runtime parser builds from the same text.

## What is compiled

| CSS | Generated code | Used by |
|-|-|-|
| `MauiCss` items (`.css` files) | A class whose module initializer registers the file's rules for its resource path | `StyleSheet.FromResource`, i.e. `<StyleSheet Source="..."/>` and `StyleSheet.FromResource` calls |
| CSS inlined in XAML (`<StyleSheet>label { ... }</StyleSheet>`) | A `StyleSheet.CreateCompiled(...)` expression | XAML inflated by the source generator |

Embedded CSS resources are unchanged. When no compiled rules are registered for a resource
(for example, an assembly built before this feature), `FromResource` reads and parses the
resource as before. Hot Reload keeps working: CSS content provided by the Hot Reload resource
provider takes precedence over the compiled rules, and is parsed into the same `StyleSheet`
instance that was given to the provider.

## Same grammar as the runtime parser

The generator reads CSS with the runtime's own tokenizer and selector parser
(`CssReader`, `TextReaderExtensions`, `CharExtensions` and `Selector` are linked from
Controls.Core into the generator), and follows the same rules as `StyleSheet.Parse` and
`Style.Parse`. At runtime, `StyleSheet.CreateCompiled` parses each selector with
`Selector.Parse` and adds the declarations exactly as `Style.Parse` would have stored them.
Unit tests compile and load the generated code, and compare the resulting stylesheet with
`StyleSheet.FromString` for the same text.

When the runtime parser would throw for a stylesheet (at-rules such as `@media`, pseudo-classes,
attribute selectors, a property declared twice in one rule, ...), nothing is compiled for it: it
keeps being parsed at runtime, where it fails as before.

## Diagnostics

| Id | Severity | Meaning |
|-|-|-|
| `MAUIG1050` | Warning | The runtime parser rejects the stylesheet, so it throws when it is loaded. It isn't compiled. |
| `MAUIG1051` | Info | Part of the stylesheet is silently ignored by the runtime parser, for example a last declaration without a terminating `;` (`label { color: red }`), or a rule that isn't closed. |

## Runtime APIs

The generated code calls `StyleSheet.RegisterCompiled`, `StyleSheet.CreateCompiled` and the
`CompiledCssRule` constructor. These APIs are public only because generated code lives in the
app's assembly; they are hidden from IntelliSense and aren't intended to be called directly.

`StyleSheet.CreateCompiled` honors `MauiCssEnabled` like `StyleSheet.FromString`: when CSS is
disabled it throws `NotSupportedException` for any stylesheet that has a rule.

## Enhanced CSS

With `MauiEnhancedCssEnabled=true` ([Enhanced CSS](EnhancedCss.md)), the generator compiles
stylesheets with the enhanced grammar instead, through `StyleSheet.RegisterCompiledEnhancedCss`
and `StyleSheet.CreateCompiledEnhancedCss`. Parts the enhanced grammar skips are reported as
`MAUIG1051`; `MAUIG1050` doesn't apply, because the enhanced grammar never fails a whole
stylesheet. Without the property, a `MAUIG1050` warning mentions it when the enhanced grammar
would load the stylesheet.
