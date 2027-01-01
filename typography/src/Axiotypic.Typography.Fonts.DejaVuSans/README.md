# Axiotypic.Typography.Fonts.DejaVuSans

This library holds one font, DejaVu Sans, for a program that has no font of its own to supply. The same bytes give the
same text on every computer. It works without installed fonts.

## Use the font

`DejaVuSans.Regular` is a `FontFace`, as [Axiotypic.Typography][typography] loads from a file.

```csharp
using System.Text;
using Axiotypic.Typography.Fonts;

var face = DejaVuSans.Regular;

// Print the outline of an A at a size of 12.
if (face.TryGetGlyphId(new Rune('A'), out var glyphId))
{
    var scale = 12.0 / face.UnitsPerEm;
    foreach (var segment in face.GetOutline(glyphId).Segments)
    {
        Console.WriteLine($"{segment.Kind} {segment.X * scale} {segment.Y * scale}");
    }
}
```

```fsharp
open System.Text
open Axiotypic.Typography.Fonts

let face = DejaVuSans.Regular

// Print the outline of an A at a size of 12.
match face.TryGetGlyphId(Rune 'A') with
| true, glyphId ->
    let scale = 12. / float face.UnitsPerEm

    for segment in face.GetOutline(glyphId).Segments do
        printfn $"{segment.Kind} {segment.X * scale} {segment.Y * scale}"
| _ -> printfn "The font has no A."
```

The first use loads the font, and each later use gives the same instance. Any number of threads can ask for it at once.

The font covers 5,906 characters, including Greek and the mathematical minus. Its file has 756,072 bytes. A trimmed
program that never uses `DejaVuSans` does not carry it.

## Licenses

The code is under the MIT License. The font is version 2.35 of DejaVu Sans, unchanged, under the license of the DejaVu
fonts. That license allows you to pass the font on inside a program, but not to sell it by itself. A changed copy
needs another name. [LICENSE.txt][license] holds both licenses.

## Scope

The library supplies the regular weight only. It does not find system fonts or synthesize bold or italic faces. Load
only trusted fonts when supplying a different face to `FontFace.Load`. See [a default face][a-default-face] for why
the library has this font.

[typography]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/typography/src/Axiotypic.Typography/README.md
[license]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/typography/src/Axiotypic.Typography.Fonts.DejaVuSans/LICENSE.txt
[a-default-face]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/typography.md#a-default-face
