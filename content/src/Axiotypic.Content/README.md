# Axiotypic.Content

Let a value describe itself once, as headings, text, tables and images. A writer then turns the description into text. The
package targets .NET 11, depends on no other package, and works with trimming, Native AOT and .NET in the browser.

This first version writes plain text. Writers for a terminal, Markdown and HTML will use the same descriptions.

## Write a report

`output` is any `TextWriter`:

```csharp
using Axiotypic.Content;

using var page = new TextContentWriter(output);
page.WriteHeading(1, "Dose study");
page.WriteLine($"The mean response is {mean:F2} in {rows} rows.");
page.Write(summary);
```

```fsharp
open Axiotypic.Content

use page = new TextContentWriter(output)
page.WriteHeading(1, "Dose study")
page.WriteLineFormat($"The mean response is {mean:F2} in {rows} rows.")
page.Write summary
```

- **F# uses `WriteFormat`, `WriteLineFormat` and `options.Format`** where C# uses `Write`, `WriteLine` and `options.Text`.
  With the C# names, F# makes the text before the writer sees it, so a `RichText` inside it loses its style.
- **Numbers and dates use the invariant culture** unless you set `FormatProvider` in the options. The culture of the
  machine never matters.
- **`WriteLine` ends a line, and the lines form one paragraph.** `WriteLine()` on an empty line starts another. A
  heading, a table or any other block also ends the paragraph.
- **A table cannot go inside a line.** `$"The data: {table}"` throws an exception that says to call `Write`.
- **`TextContentWriter.Render(value)`** returns the text of one value.

## Close the output

The writer leaves the output open, because whoever creates an output closes it. To hand that job over, set `CloseOutput`:

```csharp
using var page = new TextContentWriter(new StreamWriter("report.txt")) { CloseOutput = true };
```

```fsharp
use page = new TextContentWriter(new StreamWriter("report.txt"), CloseOutput = true)
```

## Describe your own type

```csharp
public sealed class DoseSummary(string drug, double mean, double lower, double upper) : IContentSource
{
    public RichContent ToContent(ContentOptions options) => RichContent.Create(
        new HeadingBlock(1, drug),
        new ParagraphBlock(options.Text($"Mean {mean:F2}, 90% interval {lower:F2} to {upper:F2}.")));
}
```

```fsharp
type DoseSummary(drug: string, mean: float, lower: float, upper: float) =
    interface IContentSource with
        member _.ToContent options =
            RichContent.Create(
                HeadingBlock(1, drug),
                ParagraphBlock(options.Format($"Mean {mean:F2}, 90%% interval {lower:F2} to {upper:F2}."))
            )
```

Number the headings from 1. The writer puts them below the last heading that the caller wrote.

A block does not know the culture. So in C#, `new ParagraphBlock($"Rows {count}")` with a number does not compile, and the
error says to use `options.Text`.

## Make a table

```csharp
var table = TableBlock.Create(options, doses,
    new("Drug", dose => dose.Drug),
    new("Mean", dose => dose.Mean));
page.Write(new TableBlock(table) { Title = "Doses" });
```

```fsharp
let table =
    TableBlock.Create(
        options,
        doses,
        ContentColumn("Drug", (fun dose -> box dose.Drug)),
        ContentColumn("Mean", (fun dose -> box dose.Mean))
    )

page.Write(TableBlock(table, Title = "Doses"))
```

- **Alignment.** A column in which every value is a number goes to the right. Set `Alignment` to choose.
- **Digits.** A floating-point number shows six significant digits, and never loses one before the decimal point. If that
  changed a number, the table says so. Set `Format` on a column, or `MaxDigits` in the options, to choose. A number in a
  sentence keeps all its digits unless you give a format, because a sentence has no place for the note.
- **Empty cells.** A `null` leaves the cell empty.

## Change how a type looks

A formatter in the options comes before the content of the value itself. It can ask for the usual content and add to it:

```csharp
var options = new ContentOptions
{
    Formatters = ContentFormatters.Empty.With<DoseSummary>((summary, inner) =>
        RichContent.Create(new HeadingBlock(1, "Study")).Add(inner.GetContent(summary).Nest())),
};
```

```fsharp
let formatters =
    ContentFormatters.Empty.With<DoseSummary>(fun summary inner ->
        RichContent.Create(HeadingBlock(1, "Study")).Add(inner.GetContent(summary).Nest()))

let options = ContentOptions(Formatters = formatters)
```

## Values that somebody else wrote

- Text shows as it is. A control character, or one that reverses the direction of text, shows as an escape such as
  `\u001B`.
- A link must be an `http`, `https` or `mailto` address. Any other fails where you make it.
- **No writer escapes the markup in a `RawBlock`.** Escape each value in it for its format first.
