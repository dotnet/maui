---
description: "Guidelines for writing XAML unit tests in the Controls.Xaml.UnitTests project"
applyTo: "src/Controls/tests/Xaml.UnitTests/**"
---

# XAML Unit Testing Guidelines

This guide provides conventions for writing XAML unit tests in `src/Controls/tests/Xaml.UnitTests/`.

## 1. File Naming and Location for Issue Tests

When writing a test for a GitHub issue:

- **Location**: Place the test file in the `Issues/` folder
- **Naming convention**: `MauiXXXXX.xaml` and `MauiXXXXX.xaml.cs` (where XXXXX is the GitHub issue number)

**Example:**
```
src/Controls/tests/Xaml.UnitTests/Issues/
├── Maui12345.xaml
└── Maui12345.xaml.cs
```

## 2. Basic Test Pattern

Most unit tests will:
1. Check that the XAML page can be created/inflated
2. Perform some assertions on the created page
3. Apply to both `XamlInflator` test variations (Runtime and SourceGen) where relevant

**XAML file (Maui12345.xaml):**
```xaml
<?xml version="1.0" encoding="utf-8" ?>
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             x:Class="Microsoft.Maui.Controls.Xaml.UnitTests.Maui12345">
    <!-- Your test content -->
</ContentPage>
```

**Code-behind (Maui12345.xaml.cs):**
```csharp
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui12345 : ContentPage
{
    public Maui12345()
    {
        InitializeComponent();
    }

    [Collection("Issue")]
    public class Tests
    {
        [Theory]
        [XamlInflatorData]
        internal void MyTest(XamlInflator inflator)
        {
            var page = new Maui12345(inflator);
            Assert.NotNull(page);
            // Additional assertions
        }
    }
}
```

**Note**: Use explicit `[InlineData]` values when only particular inflators apply. Only add setup or cleanup if the test requires it (e.g., for `DispatcherProvider` or `Application.Current`).

## 3. Testing Source Generation

When the test specifically validates compile-time behavior for a specific inflator:

**Source Generation:**
```csharp
using static Microsoft.Maui.Controls.Xaml.UnitTests.MockSourceGenerator;

[Theory]
[XamlInflatorData]
internal void MyTest(XamlInflator inflator)
{
    if (inflator == XamlInflator.SourceGen)
    {
        var result = CreateMauiCompilation()
            .WithAdditionalSource(
"""
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

[XamlProcessing(XamlInflator.Runtime, true)]
public partial class Maui12345 : ContentPage
{
    public Maui12345() => InitializeComponent();
}
""")
            .RunMauiSourceGenerator(typeof(Maui12345));
        Assert.Empty(result.Diagnostics); // or Assert.NotEmpty for error cases
    }
    else
    {
        var page = new Maui12345(inflator);
        Assert.NotNull(page);
    }
}
```

## 4. Handling Invalid Code Generation

When testing scenarios where code generation is **expected to fail** or produce invalid code, use special file extensions to prevent build failures:

| Extension | Behavior | Use Case |
|-----------|----------|----------|
| `.rt.xaml` | Runtime inflation only | SourceGen should fail, but runtime should work |
| `.sgen.xaml` | SourceGen only | Only source-generated inflation is under test |
| `.rtsg.xaml` | Runtime + SourceGen | Explicitly exercise both supported inflators |

**Why?** The test project maps these extensions to `MauiXaml` inflator metadata. For example, `.rt.xaml` keeps invalid source-generator input out of the project build while `MockSourceGenerator` can test its diagnostics.

**Example:**
```
Issues/
├── Maui12345.rt.xaml      # Only inflated at runtime (compiler/sourcegen skip)
└── Maui12345.xaml.cs
```

## Quick Reference

| Scenario | Location | Naming | Special Extension |
|----------|----------|--------|-------------------|
| Issue test | `Issues/` | `MauiXXXXX.*` | None (unless invalid codegen) |
| Invalid SourceGen | `Issues/` | `MauiXXXXX.rt.xaml` | `.rt.xaml` |
| Test SourceGen | Anywhere | Any | Use `MockSourceGenerator` |

Use Runtime and SourceGen as the supported inflators; target only the applicable mode for mode-specific tests.

## Related Documentation

- `.github/copilot-instructions.md` - General MAUI development guidelines
- `.github/instructions/uitests.instructions.md` - UI testing guidelines (different from XAML unit tests)
