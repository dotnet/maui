# Text to path

`ITextPathService` converts a single line of text into a `PathF` made of glyph outlines. The result is
ordinary `PathF` geometry, so it is drawn, stroked and clipped with the existing `ICanvas` APIs. There is no
new control, shape, geometry type, XAML support or rendering abstraction.

## API

```csharp
namespace Microsoft.Maui.Graphics;

public interface ITextPathService
{
    PathF GetTextPath(string? text, IFont? font, float fontSize, TextPathOrigin origin = TextPathOrigin.TopLeft);
}

public enum TextPathOrigin
{
    TopLeft = 0,  // (0,0) is the top of the native line box
    Baseline = 1, // (0,0) is on the baseline
}
```

`Microsoft.Maui.Graphics.Platform.PlatformTextPathService` implements the interface on Android, iOS,
Mac Catalyst, macOS and Windows. The platform-neutral `net` and `netstandard` targets expose only the
interface and enum.
The deprecated standalone `Microsoft.Maui.Graphics.Win2D.WinUI.Desktop` package does not get the API.

In a .NET MAUI app, `ConfigureFonts` registers an internal `ITextPathService` implementation on Android,
iOS, Mac Catalyst and Windows. It resolves the font with `IFontManager`, so aliases registered with
`AddFont`/`AddEmbeddedResourceFont` work, numeric weights are mapped to the nearest standard weight, and
italic and oblique styles are honoured. Constructing `PlatformTextPathService` directly resolves font names
like `PlatformCanvas` does and does not know about registered aliases.

## Usage

```csharp
public sealed class OutlinedTitle(ITextPathService textPaths) : IDrawable
{
    readonly PathF _title = textPaths.GetTextPath("MAUI", new Font("OpenSansSemibold"), 64);

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.SaveState();
        canvas.Translate(20, 20);

        canvas.FillColor = Colors.CornflowerBlue;
        canvas.FillPath(_title, WindingMode.NonZero);

        canvas.StrokeColor = Colors.Black;
        canvas.StrokeSize = 2;
        canvas.DrawPath(_title);

        canvas.RestoreState();
    }
}
```

Resolve the service from the app services (for example by constructor injection, or from
`Handler.MauiContext.Services`). Use `canvas.ClipPath(path, WindingMode.NonZero)` to clip later drawing to
the text. Use `path.GetBoundsByFlattening()` (ink bounds) to center or align the result, and
`canvas.Translate`/`canvas.Scale` or `PathF.Transform` to place it.

## Contract

- `fontSize` uses the same units as `ICanvas.FontSize`. It must be positive and finite; otherwise
  `ArgumentOutOfRangeException` is thrown. Undefined `TextPathOrigin` values also throw.
- `null`, empty and whitespace-only text returns an empty path.
- The text is laid out on one line. Line terminators (`\r\n`, `\n`, `\r`, NEL, LS, PS, FF) are
  treated as spaces and nothing wraps.
- `TopLeft` places the top of the native line box at y = 0; `Baseline` places the baseline at y = 0.
  In both modes x = 0 is the start of the first advance. Glyph ink can extend outside these edges.
- Each call returns a new `PathF` owned by the caller. The services keep no mutable state and can be
  used from any thread that the native text stack supports.
- Fill and clip with `WindingMode.NonZero`. The services don't normalize contour direction; they keep
  the native direction so counters and overlapping contours behave as the font intends.
- Accessibility font scaling is not applied.

## Platform implementations

| Platform | Font resolution (direct service) | Outline source | Segments |
| --- | --- | --- | --- |
| Android | `IFont.ToTypeface()` | `Paint.getTextPath` | API 34+: lines, quadratics, cubics (conics approximated by cubics). Earlier: flattened with `PathMeasure` at about 1/32 em |
| iOS, Mac Catalyst, macOS | `IFont.ToCTFont()` plus bold/italic symbolic traits | `CTLine` runs and `CTFont.GetPathForGlyph` | Lines, quadratics, cubics |
| Windows | `IFont.ToCanvasTextFormat()` | `CanvasGeometry.CreateText` simplified to cubics and lines | Lines, cubics |

Native objects created by the services (paints, paths, `CTFont`, `CTLine`, runs, glyph paths, text
formats, layouts and geometries) are disposed. Shared objects owned elsewhere (`Typeface` instances,
fonts cached by `IFontManager`, and the shared Win2D `CanvasDevice`) are not.

## Limitations

- **Multiline text, wrapping and paragraph alignment are out of scope.**
- Shaping, bidi, ligatures and font fallback are whatever the native single-line API provides. Results
  are not guaranteed to match native label rendering pixel for pixel, and glyph shapes and line-box metrics
  differ slightly between platforms.
- Glyphs without vector outlines, such as bitmap color emoji (`sbix`, `CBDT`) contribute no geometry.
  Color font layers are not reproduced; only outlines are returned.
- On Android before API 34, curves are approximated with line segments. Very large paths have more
  segments, and curved edges look faceted at extreme zoom.
- With `PlatformTextPathService` on Apple platforms, intermediate weights resolve to the regular or
  bold face. Use the registered service for numeric weights.
- Tabs, rich text, variable-font axes and OpenType feature selection aren't exposed.
- There is no Skia implementation.

## Manual validation

These behaviors need checks on real devices:

- Android API 33 (flattened outlines) and API 34+ (curves): Latin text, a `ConfigureFonts` alias, bold
  and italic, and a string containing an emoji.
- iOS and Mac Catalyst: system font, a registered alias, numeric weights (for example 300 and 600), and
  fallback characters (CJK or symbols) that use a different font from the requested one.
- Windows packaged and unpackaged: a registered alias (unpackaged apps use a different font URI), bold
  and italic, and that `FillPath(..., WindingMode.NonZero)` leaves counters such as "O" and "B" empty.
- Every platform: `DrawPath`, `FillPath` and `ClipPath` produce consistent results, and `Baseline` paths
  line up with `canvas.DrawString` drawn at the same baseline.

Automated coverage is in `src/Graphics/tests/DeviceTests/Tests/TextPathServiceTests.cs` and
`src/Core/tests/DeviceTests/Services/TextPathServiceTests.cs`.
