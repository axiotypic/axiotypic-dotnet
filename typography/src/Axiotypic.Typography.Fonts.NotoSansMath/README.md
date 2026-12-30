# Axiotypic.Typography.Fonts.NotoSansMath

This library holds one font, Noto Sans Math, for mathematical symbols that a text font lacks. The same bytes give the
same symbols on every computer. It works without installed fonts.

## Use the font

`NotoSansMath.Regular` is a `FontFace`, as [Axiotypic.Typography][typography] loads from a file. Add it to the
`FallbackFaces` of a style. Layout can then use it for a whole cluster when the primary font lacks a character
or a requested variation.

```csharp
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

var style = new TextStyle(DejaVuSans.Regular, size: 12) { FallbackFaces = [NotoSansMath.Regular] };
var line = TextLayout.SingleLine("β̂ ∼ 𝒩(μ, σ²)", style);
Console.WriteLine(line.Advance);
```

```fsharp
open System.Collections.Immutable
open Axiotypic.Typography
open Axiotypic.Typography.Fonts

let style =
    TextStyle(DejaVuSans.Regular, size = 12., FallbackFaces = ImmutableArray.Create NotoSansMath.Regular)

let line = TextLayout.SingleLine("β̂ ∼ 𝒩(μ, σ²)", style)
printfn $"{line.Advance}"
```

These examples also need [Axiotypic.Typography.Fonts.DejaVuSans][dejavu]. The default style of
[Axiotypic.Plot][plot] uses the same two fonts in this order.

The first use loads the font, and each later use gives the same instance. Any number of threads can ask for it at once.

The font covers 2,919 characters. They include 918 of the 950 characters that Unicode 16 classes as mathematical symbols,
and all 996 letters and digits of the Mathematical Alphanumeric Symbols block. Its file has 657,440 bytes. A trimmed
program that never uses `NotoSansMath` does not carry it.

## Licenses

The code is under the MIT License. The font is version 3.000 of Noto Sans Math, unchanged, under the SIL Open Font
License 1.1. That license allows you to pass the font on inside a program, but not to sell it by itself.
[LICENSE.txt][license] holds both licenses.

## Scope

The library supplies the regular weight only. The font has no accented Latin letters and no superscript digits, so do
not use it as the first font for ordinary text. The library does not lay out formulas with fractions or roots. See [a
default face][a-default-face] for why Plot uses this font.

[typography]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/typography/src/Axiotypic.Typography/README.md
[dejavu]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/typography/src/Axiotypic.Typography.Fonts.DejaVuSans/README.md
[plot]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/plot/src/Axiotypic.Plot/README.md
[license]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/typography/src/Axiotypic.Typography.Fonts.NotoSansMath/LICENSE.txt
[a-default-face]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/typography.md#a-default-face
