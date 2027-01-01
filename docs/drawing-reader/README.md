# Read a finished picture from outside the library

Any program can read a finished `Picture`, so it can draw a chart with something other than our SVG and raster writers.
The first user would be a WinUI control that turns a Plot figure into Windows composition shapes and animates it.

**Design.** A reader derives from an abstract class, `PictureSink`, and calls one method, `Picture.Replay`. The recorded
steps stay internal. Plot gives each panel and layer a name made from its key.

**Proposal.** To match single bars or points between two layouts, add item numbers later. Names cannot do that.

**Result.** A writer outside the library, built on the sink alone, gave the same bytes as `SvgWriter` for the figure in
this folder and for the 51 figures that the Plot tests keep. A replay costs 224 bytes for these figures, however many
points they have. Nothing here has been tried with Windows composition.

## The sink

```csharp
picture.Replay(sink);

public abstract class PictureSink
{
    public abstract void FillPath(Path2D path, Rgba32 color);
    public abstract void DrawPath(Path2D path, Pen pen);
    public abstract void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline);
    public abstract bool BeginPicture(Picture picture, Affine2D transform, RectD? clip);
    public abstract void EndPicture();
    public virtual bool BeginText(string text, Picture outlines, PointD baseline);
    public virtual void EndText();
    public virtual void BeginPart(string name);
    public virtual void EndPart();
}
```

- Marks arrive in paint order. The names follow `PictureBuilder`, which recorded them.
- `BeginPicture` returns whether to look inside. A sink that has prepared a picture before can place its copy instead.
- By default, `BeginText` calls `BeginPicture` with the outlines, so a sink that ignores text still draws it.
- The same path, pen or picture object can arrive many times. A sink can prepare each once and find it by reference.

F# can derive from the class as it is.

## Why not publish the recorded steps

| Subject | Sink | Public step types |
| --- | --- | --- |
| New kinds of step | A new virtual method. Old sinks still compile and run. The method draws the same thing with older ones, or throws `NotSupportedException`. | Every `switch` over the steps needs a new case, which our [versioning policy](../versioning.md#version-numbers) calls a breaking change. The library has nowhere to put a fallback. |
| Clips and transforms | Arguments of `BeginPicture`, not yet applied to the marks. | Properties of the nested step. The reader keeps its own stack. |
| Gradients, which do not exist yet | A new method, for example a fill that takes a brush. The library can send strips of plain color where they look the same. | A new step type, or a changed type for the color. Both break readers. |
| Glyph runs | `BeginText` gives the original text, its outlines and its baseline. | The same data. |
| Storage | Free to change. | Fixed. The step that only `MixedSvgWriter` uses would become public too. |
| Cost | One virtual call for each step, and a small stack. | Nothing beyond the reader's own stack. |

A reader that asks for one step at a time, as `Utf8JsonReader` does, has the same trouble with new kinds as public types.
An interface could grow in the same way as the class, through default methods. The class is simpler to derive from in F#.

The [drawing plan](../drawing-typography-plan.md) also keeps the steps internal. It allows a public renderer "once another
renderer shows which operations it needs".

**Glyphs.** A picture holds outlines and text, but no font or glyph numbers. Each glyph of a font is one shared path,
so a control can prepare it once and reuse it in every layout. A control that wants Windows to draw the text itself
needs the font as well. That would be a later addition to Drawing.Text.

**Repeated pictures.** A picture can hold another twice, which holds another twice, and so on. A small picture can then
replay as a very large number of marks. A sink for untrusted input needs a limit, or must return `false` for a picture
that it has seen.

## Cost

Release build, .NET 11.0.1, Windows x64. The sink counts its calls and does nothing else.

| Replay | Calls | Allocated | Time |
| --- | --- | --- | --- |
| Two panels with bars, a line and points | 141 | 224 bytes | under 1 µs |
| 1,000 points | 52 | 224 bytes | under 1 µs |
| 100,000 points | 52 | 224 bytes | under 1 µs |

The points of a layer arrive in one call, as a span over the recorded positions. The 224 bytes are the two stacks, for
nested pictures and for names. They grow with depth, not with the number of marks. A picture with neither allocates
nothing.

Naming the panels and layers adds to each layout:

| Layout | Without names | With names |
| --- | --- | --- |
| Two panels and four layers | 252,208 bytes | 257,664 bytes |
| One layer of 100,000 points | 3,370,304 bytes | 3,372,224 bytes |

Any change in layout time was smaller than the difference between runs.

## Which mark is the same

### Panels and layers: use the names

Plot draws each panel with `DrawPart` under its key and, inside it, each layer. The sink receives `panel-1`, then
`panel-1/first`, which leads to the same layer in the next layout. The names do not change the SVG.

A layer's name holds the key of its panel because a layer can have any key, also `panel-1`. A panel's key never has a slash,
so no layer can have the name of a panel. `MixedSvgWriter` looks for a name at every depth, and with equal names it would
turn the axes and labels into a bitmap too. With the panel in the name, it also finds the layer in that panel alone.

This has two consequences:

- **Default keys follow position.** Without `WithKey`, a new first layer takes over `layer-1` and moves the others. An
  animated figure needs its own keys.
- **Only layers have names.** Axes with their labels, grid lines, titles and the legend belong to the panel or the
  figure.

Each recorded name also holds its depth. Without it, a reader could not tell whether an empty part at the end of another
is inside it or after it.

A nested picture that shows nothing where it is placed is not recorded, so its parts do not arrive. Plot is not affected,
because each panel has at least the lines of its axes.

### Bars and points: names are not enough

The prototype lays out the same figure twice. In the second, the first region has fallen to zero:

```text
panel-1/first: 4 then 3
```

A bar of no height has no shape, so the second bar is now the first in the path. A reader that matches by position would
turn North into East. Missing values and values outside the axis limits leave gaps in the same way.

A name for each bar would not help. All bars of a layer are one path, so that no seam shows where they touch. Splitting
them would bring back the seams and change every file. A name for each of 100,000 points would also cost far more than
the point.

### Next step: item numbers

Let a recorded path or set of symbols carry one number for each contour or position: the row of the layer it came from.
This is a design only. It is not in the prototype.

- `PictureBuilder` gets overloads that take the numbers. `PictureSink` gets virtual methods that pass them on and, by
  default, call the present ones. Neither breaks anything.
- Contours with equal numbers are one mark, such as a box and its whiskers. A line or a band is one mark for the layer.
- The numbers need at most 4 bytes for each mark. For 100,000 points that is 0.4 MB beside 1.6 MB of positions.

A row number alone does not survive sorting or inserting rows. Plot knows the categories and bins, so it should compare
two layouts and say which item was which: first by panel key, layer key and kind of mark, then by category or by both
edges of a bin, and otherwise by row. A caller whose rows move would supply a key for each. The same numbers would let a
control tell which row the pointer is over.

## Run the prototype

```shell
dotnet run --file docs/drawing-reader/Prototype.cs -c Release --
```

It draws the figure, compares the two files, measures the replays and prints the names. The exit code is 1 if the files
differ. The files here see only the public API of Drawing and Plot. They compile their own copy of three internal helpers
that format numbers and text for SVG.

| File | Purpose |
| --- | --- |
| [SvgSink.cs](SvgSink.cs), [SvgPlan.cs](SvgPlan.cs) | Write SVG from the sink |
| [LevelSink.cs](LevelSink.cs) | List the symbols, pictures and texts, without drawing |
| [PartSink.cs](PartSink.cs) | Count the shapes under each name |

`SvgSink` refuses a picture that reaches more than 10,000 units from its origin. `SvgWriter` moves such a picture closer.

## Still open

- **Windows composition.** Draw one figure with it through the sink. It may need an operation that SVG does not.
