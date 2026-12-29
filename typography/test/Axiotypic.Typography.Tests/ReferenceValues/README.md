# Reference values

The Typography tests compare their results with the JSON files in this directory. HarfBuzz 15.0.0 supplied every
result, from the [test fonts](../Fonts/README.md). The .NET build and tests only read the files, so they do not need
Python or HarfBuzz.

| File | Contents |
| --- | --- |
| `shaping-cases.json` | 64 short texts in five fonts, with the glyphs that each one gives. Most are difficult inputs, such as combining marks and joiners. |
| `feature-cases.json` | 50 texts in four fonts, with chosen languages and font features. |
| `glyphs.json` | The advance and a digest of the outline of all 20,704 glyphs in the seven fonts, and a digest of the glyph for each character. |
| `outlines.json` | Eleven outlines in full, to help find out why a digest differs. |

A glyph in the two case files is a row of glyph ID, start in the UTF-16 text, x advance, x offset and y offset. All
lengths in the case files and all advances are in design units of the font.

## Check or update the values

Install [uv](https://docs.astral.sh/uv/) and run the script from this directory.

```shell
uv run --locked shape.py
uv run --locked shape.py --write
```

The first form compares and changes nothing. It exits with an error if a value differs. The second form writes the
values that differ. Before rewriting a case file, it checks that only the expected glyph arrays change. Run the first
form before and after the second, and explain every difference in the pull request.

After changing the writer, run `uv run --locked python -m unittest` here. It uses a temporary case file.

To add a case, write its line with any glyph row, such as `"glyphs":[[0,0,0,0,0]]`, and use `--write`. Then change the
number of cases in the table above and in `TestFontTests.cs`. To add or replace a font, follow the
[font guide](../Fonts/README.md#add-or-replace-a-font). It lists the hashes and numbers to change by hand.

To move to another HarfBuzz version, edit `pyproject.toml` and the versions in `shape.py`, then run `uv lock`.

## How an outline becomes a digest

Two correct readers can start a contour at different points, so the text that is hashed does not depend on the start.

1. Double every coordinate. Some points are on half a unit.
2. Write each contour as the steps around it: `Lx,y` for a line to a point, or `Qcx,cy,x,y` for a curve with one
   control point. Include the line that closes the contour. Leave out lines with no length.
3. Of all the steps that a contour could start from, choose the one that gives the smallest list of numbers. Compare
   step by step, and compare two steps number by number. If one step begins with the whole of the other, the shorter
   is smaller.
4. Join the steps with spaces, and the contours with line feeds in font order. A glyph with no outline gives an empty
   text.
5. Take the first 16 hexadecimal digits of the SHA-256 of that text.

## How a character map becomes a digest

Go through every Unicode character in order, without the surrogates. For each one that has a glyph, write its number in
hexadecimal, a space and the glyph ID, such as `41 36`. Join these with line feeds and take the digest as in step 5
above. `characters` holds the number of lines.
