# Axiotypic.Content

Let a value describe itself once, as headings, text, tables and images. A writer then turns the description into text. The
package targets .NET 11, depends on no other package, and works with trimming, Native AOT and .NET in the browser.

There is a writer for plain text, a terminal, Markdown and HTML. All four use the same description.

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
- **`TextContentWriter.Render(value)`** returns the text of one value. `MarkdownContentWriter` and `HtmlContentWriter` have
  the same method.

## Write to a terminal

`ConsoleContentWriter` has the same calls. The
[sample](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/samples/EveryBlock/README.md) shows every
kind of block.

```csharp
using var page = new ConsoleContentWriter(Console.Out);
page.WriteHeading(1, "Dose study");
page.Write(summary);
```

```fsharp
use page = new ConsoleContentWriter(Console.Out)
page.WriteHeading(1, "Dose study")
page.Write summary
```

- **Styles.** Headings, titles and strong text are bold. Stressed text is underlined, and so is a heading of level 1. There
  is no color.
- **Width.** Each line fits the terminal. Long text wraps, and so do the widest columns of a table. No column gets
  narrower than 10 characters, and a number never breaks across lines, so a table with many columns can still be too wide.
- **Columns.** If a table that has `CanDropColumns` is still too wide, the writer leaves out more columns from the
  middle and says how many.
- **Figures** become [files that you can open](#open-a-figure).
- **Other output.** If the output is redirected, or is not `Console.Out`, the text is the same as from
  `TextContentWriter`. If a console on Windows refuses escape sequences, the lines still wrap but have no styles.
- **A browser** has no terminal. The compiler reports a call to this writer from code for the browser.

The writer asks the console what it can show. To choose for yourself, for example in a test, set `Terminal`:

```csharp
using var page = new ConsoleContentWriter(output) { Terminal = new() { Width = 80, UsesEscapes = true } };
```

```fsharp
use page = new ConsoleContentWriter(output, Terminal = TerminalSettings(Width = 80, UsesEscapes = true))
```

If your program puts the text in memory first, read the settings from the real output with
`TerminalSettings.For(Console.Out)`.

### Open a figure

A terminal cannot show a figure. So the writer saves a web page and shows its path:

```text
Response by dose
The response rises with the dose.
/tmp/axiotypic-Xk2f9a/response-by-dose.html
```

The page has the figure, its title, its description and the tables behind it. The path is also a link, if the terminal
supports links. Over SSH or from a container, copy the file to your own computer first. The path stays on one line, even
on a narrow terminal, so that you can copy it. The writer never opens the page.

- **The file stays.** It must still open after your program ends, so the writer does not delete it. A figure can hold
  private data, so delete the file when you no longer need it.
- **The directory.** Each writer makes one temporary directory, when it saves its first figure. On Linux and macOS only
  you can read it.
- **Redirected output** has the title and the description, and the writer saves no file.
- **Errors.** If the temporary directory cannot hold the file, the text gives the reason in place of the path, and your
  program carries on. An error while the figure is made reaches your program.

`FileDirectory` says where to save the figures, and `Files` says when. The default, `SavedFiles.AtTerminal`, saves none
from redirected output, even if you choose a directory. `Always` saves them from any output, and `Never` saves none:

```csharp
using var page = new ConsoleContentWriter(Console.Out) { Files = SavedFiles.Always, FileDirectory = "figures" };
page.Write(figure);
```

```fsharp
use page = new ConsoleContentWriter(Console.Out, Files = SavedFiles.Always, FileDirectory = "figures")
page.Write figure
```

- **Use the directory for these files alone.** The name of a file comes from the title of its figure, and the writer
  replaces a file from an earlier run that has that name. Two figures with one title get two files.
- **Errors reach you.** If you choose the directory, the writer throws the error when it cannot save a file.
- **If you set `Terminal`,** settings with a width or escape sequences count as a terminal. In a test, also set `Files`
  to `SavedFiles.Never`.

## Write Markdown

`MarkdownContentWriter` writes Markdown that GitHub and Quarto both read. `Images` names the directory for the image files
and the path from the document to it:

```csharp
using var page = new MarkdownContentWriter(new StreamWriter("docs/report.md"))
{
    CloseOutput = true,
    Images = new ImageFolder("docs/images", "images"),
};
page.WriteHeading(1, "Dose study");
page.Write(figure);
```

```fsharp
use page =
    new MarkdownContentWriter(
        new StreamWriter("docs/report.md"),
        CloseOutput = true,
        Images = ImageFolder("docs/images", "images")
    )

page.WriteHeading(1, "Dose study")
page.Write figure
```

- **Use the directory for these files alone.** The name of a file comes from the title of its image, and the writer replaces
  a file that has that name. Two images with one title get two files.
- **Without `Images`,** the document has the title and the description of each image.
- **In a GitHub comment,** text such as `#12` can still become a link to an issue.

## Write HTML

`HtmlContentWriter` writes part of a page. Set `Page` for a complete one:

```csharp
using var page = new HtmlContentWriter(new StreamWriter("report.html"))
{
    CloseOutput = true,
    Page = new HtmlPage("Dose study"),
};
page.WriteHeading(1, "Dose study");
page.Write(figure);
```

```fsharp
use page =
    new HtmlContentWriter(new StreamWriter("report.html"), CloseOutput = true, Page = HtmlPage "Dose study")

page.WriteHeading(1, "Dose study")
page.Write figure
```

- **Images are inside the page,** so it is one file.
- **A complete page** has its own styles, and a content security policy that stops scripts and loads nothing from another
  address. Set `Language` on the `HtmlPage` if the content is not in English.
- **Part of a page** has no stylesheet. Numbers still go to the right. Your stylesheet can use the classes `content-note`,
  `content-warning` and `content-table-notes`.
- **Encoding.** Keep the default of `StreamWriter`, UTF-8, because the page says that it is in UTF-8.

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
page.WriteTable(doses, new("Drug", dose => dose.Drug), new("Mean", dose => dose.Mean));
```

```fsharp
page.WriteTable(doses, ContentColumn("Drug", _.Drug), ContentColumn("Mean", _.Mean))
```

For a title or notes, or for a table inside your own content, make the block first:

```csharp
var table = TableBlock.Create(options, doses,
    new("Drug", dose => dose.Drug),
    new("Mean", dose => dose.Mean));
page.Write(new TableBlock(table) { Title = "Doses" });
```

```fsharp
let table =
    TableBlock.Create(options, doses, ContentColumn("Drug", _.Drug), ContentColumn("Mean", _.Mean))

page.Write(TableBlock(table, Title = "Doses"))
```

- **Alignment.** A column in which every value is a number goes to the right. Set `Alignment` to choose.
- **Digits.** A floating-point number shows six significant digits, and never loses one before the decimal point. If that
  changed a number, the table says so. Set `Format` on a column, or `MaxDigits` in the options, to choose. A number in a
  sentence keeps all its digits unless you give a format, because a sentence has no place for the note.
- **Empty cells.** A `null` leaves the cell empty.
- **Many columns.** Every column shows, unless you set `CanDropColumns` on the table. A writer then shows at most 100,
  leaves out the others from the middle and says how many. `MaxColumns` in the options changes the limit, and `null`
  removes it. The table of a data frame has `CanDropColumns`.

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

- Text shows as it is. A control character, or one that changes the direction of text, shows as an escape such as
  `\u001B`.
- Some cultures put an invisible direction mark in a number or a date, such as before the minus sign in Hebrew. The mark
  stays there. So give the writer the number itself, or use `options.Text($"{value:F2}")`. In text from `ToString`, the
  mark shows as `\u200E`.
- A link must be an `http`, `https` or `mailto` address. Any other fails where you make it.
- Text cannot add markup in Markdown or HTML. Quarto replaces a shortcode such as `{{< env HOME >}}` even inside code, so
  the Markdown writer uses HTML for code that holds one. If Quarto makes a PDF or a Word file, a code block like that is
  missing from it.
- An image shows in its own frame, where a script inside it does not run.
- **No writer escapes the markup in a `RawBlock`.** Escape each value in it for its format first.
