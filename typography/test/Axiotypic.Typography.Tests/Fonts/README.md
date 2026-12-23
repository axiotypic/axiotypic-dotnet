# Test fonts

The typography tests read these six fonts. They are exact copies of published files.
`DejaVuSans.ttf` is in the [library that ships it](../../../src/Axiotypic.Typography.Fonts.DejaVuSans/README.md), so that
the repository has one copy. The build puts it beside the others. No package contains the other five.

| File | Version | Source | License |
| --- | --- | --- | --- |
| `DejaVuSans.ttf` | 2.35 | [Matplotlib 3.10.7](https://github.com/matplotlib/matplotlib/tree/v3.10.7/lib/matplotlib/mpl-data/fonts/ttf) | [Bitstream Vera and Arev licenses](LICENSE-DejaVu.txt) |
| `Inter-Regular.ttf` | 4.001 | `extras/ttf` in [Inter 4.1](https://github.com/rsms/inter/releases/tag/v4.1) | [SIL Open Font License 1.1](LICENSE-Inter.txt) |
| `NotoSans-Regular.ttf` | 2.008 | [Noto fonts at `ffebf8c`](https://github.com/notofonts/noto-fonts/tree/ffebf8c1ee449e544955a7e813c54f9b73848eac/hinted/ttf) | [SIL Open Font License 1.1](LICENSE-Noto.txt) |
| `NotoSansArabic-Regular.ttf` | 2.009 | As above | As above |
| `NotoSansDevanagari-Regular.ttf` | 2.002 | As above | As above |
| `NotoSansHebrew-Regular.ttf` | 3.000 | As above | As above |

[fonts.json](fonts.json) records the SHA-256, the number of glyphs and the download address of each file, and the path of
a font that is not in this directory. A test checks every hash.

## Add or replace a font

1. Check that its license allows redistribution, and commit the license text here.
2. Add the font to `fonts.json` and to the table above. Name a fixed version or commit as the source.
3. If you replace a font, change its SHA-256 in `shaping-cases.json` and `feature-cases.json` too. The generator stops
   if one of them differs from `fonts.json`.
4. Run the [generator](../ReferenceValues/README.md) with `--write`, and review what changed.
5. Update the numbers of fonts, glyphs, cases and full outlines in `TestFontTests.cs`, in the generator's guide and at
   the top of this page.
