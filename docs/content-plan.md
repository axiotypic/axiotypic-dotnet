# A plan for rich output from code

**Proposal.** Let a program write text, tables, figures and reports to a terminal, a Markdown file or an HTML page with
the same calls. Each type describes its content once. Each writer turns that description into its own format.

The family `content/` holds one package, [`Axiotypic.Content`](../content/src/Axiotypic.Content/README.md). It needs no
other package. See the [guide](../content/Guide.md) for the current API and examples.

## What a caller writes

`output` is any `TextWriter`. Change the class to change the format.

```csharp
using var page = new MarkdownContentWriter(output);
page.WriteHeading(1, "Dose study");
page.WriteLine($"The mean response is {mean:F2} in {rows} rows.");
page.Write(frame);
page.Write(figure);
```

```fsharp
use page = new MarkdownContentWriter(output)
page.WriteHeading(1, "Dose study")
page.WriteLineFormat($"The mean response is {mean:F2} in {rows} rows.")
page.Write frame
page.Write figure
```

| Writer | Destination |
| --- | --- |
| `TextContentWriter` | Plain text, for a log, a test or `ToString()` |
| `ConsoleContentWriter` | The same text, with bold headings, links to saved files and the width of the terminal |
| `MarkdownContentWriter` | Markdown that GitHub and Quarto both read, apart from diagrams |
| `HtmlContentWriter` | Part of a page, or a complete page |

All but `ConsoleContentWriter` have a `Render` method for a single value, such as `HtmlContentWriter.Render(frame)`, which
returns a string. A string has no terminal, so `TextContentWriter.Render` does that job.

To write a file, give `Save` a function. An error in it leaves any old file as it was:

```csharp
MarkdownContentWriter.Save("report.md", page => page.Write(frame));
```

```fsharp
MarkdownContentWriter.Save("report.md", fun page -> page.Write frame)
```

## Starting point

- **One table layout.** CommandLine, Bayesian and `BacktestReport` each had their own. All three now use the one in
  [Axiotypic.Content](../content/src/Axiotypic.Content/TableText.cs), which allows for characters that take two columns,
  long values and a console that is not Unicode.
- **Two escapers.** `DisplayText` in Axiotypic.Content and `PlanText` in
  [Modeling](../numerics/src/Axiotypic.Statistics.Modeling/PlanText.cs) both escape control characters and characters
  that reverse the direction of text. They write a line break in different ways: `\n` in `DisplayText` and `\u000A` in
  `PlanText`.
- **Types with no output.** `Console.WriteLine(figure)` used to print `Axiotypic.Plot.Figure`.
- **No Markdown or HTML.** There was no shared way to write a result for a pull request, a README or the
  [documentation site](documentation-site.md#examples-and-computed-output).

## Design choices

### 1. Describe a value once

The first idea was a formatter for each destination, such as `IConsoleValueFormatter` and `IMarkdownValueFormatter`.
Every type would then need one formatter for every destination. With 20 types and 4 writers that is 80 formatters, and a
fifth writer would need 20 more. With a shared description it is 20 descriptions and 4 writers, and a new writer works
at once for types that we have never seen.

A type implements one interface:

```csharp
public interface IContentSource
{
    RichContent ToContent(ContentOptions options);
}
```

`RichContent` is an immutable list of blocks. It cannot be called `Content`. In our own namespaces, such as
`Axiotypic.Numerics`, that name means the namespace `Axiotypic.Content`, and the code does not compile.

The set of blocks is small and closed:

| Block | Terminal | Markdown | HTML |
| --- | --- | --- | --- |
| `HeadingBlock` | Bold, or underlined in plain text | `##` | `<h2>` |
| `ParagraphBlock` | Lines | Paragraph | `<p>` |
| `ListBlock` | `-` or `1.` | List | `<ul>` or `<ol>` |
| `TableBlock` | Aligned columns | Pipe table | `<table>` with header cells |
| `CodeBlock` | Indented | Fenced | `<pre>` |
| `EquationBlock` | Text such as `beta[1]` | TeX between `$$` | `<math>` |
| `CalloutBlock`, a note or a warning | `Warning:` | Quote with a bold label | Paragraph with a class |
| `ImageBlock` | Description and a link to a file | Image file beside the document | `<img>` |
| `RawBlock`, markup for one format | Its alternative | The markup, or its alternative | The markup, or its alternative |

Text inside a block is `RichText`: plain, strong, emphasized or code, with an optional link. It can also hold an equation.
A table cell holds only `RichText`, because a Markdown table can hold nothing else.

An author writes an equation once, in a [small part of TeX](../content/Guide.md#write-an-equation). One parser reads it
into a tree, and each writer makes its own format from that tree. So no writer passes on TeX that it did not read, and a
command outside that part of TeX is an error in every format. HTML gets MathML, which needs no script, so the content
security policy of a page stays as it is.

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

Returning content, rather than writing to the writer, has three benefits. If `ToContent` throws, nothing has been
written. [ResultWriter](../commandline/src/Axiotypic.CommandLine/ResultWriter.cs) already keeps that rule. A test can
check the content without parsing text. A report can include the content of its parts.

The cost is a common vocabulary that no destination can go beyond. Two things ease that:

- **A formatter on one writer.** `ContentFormatters` holds functions for types that you do not own, or whose output you
  want to change. They belong to the options of a writer, so a formatter given only to the Markdown writer changes only
  Markdown. That covers what `IMarkdownValueFormatter` was for.
- **`RawBlock`.** It holds markup for one format and an alternative for the others. A causal graph can offer a Mermaid
  diagram in Markdown and a list of arrows elsewhere. GitHub draws a `mermaid` code block, but Quarto needs a
  [`{mermaid}` cell](https://quarto.org/docs/authoring/diagrams.html). The content uses the form for GitHub. For our
  site, a formatter on the writer gives the form for Quarto.

```csharp
var options = new ContentOptions
{
    Formatters = ContentFormatters.Empty.With<Dag>((graph, _) => RichContent.Create(
        new RawBlock("text/markdown", ToMermaid(graph), otherwise: ListArrows(graph)))),
};
using var page = new MarkdownContentWriter(output, options);
```

A writer looks for the content of a value in this order:

1. a formatter in its options, the last one added first
2. content or a block, then `IContentSource` on the value
3. the text from an `ICustomFormatter` in the `FormatProvider`, or else text, or a number or date in the culture of the
   options
4. `ToString()`, as a code block if it has several lines, so that columns stay in line

A format for one value, such as `F2` in `{mean:F2}` or on a column, comes before all four if the value is an
`IFormattable` or a custom formatter uses the format. The caller chose it for that value, and a formatter covers a whole
type. The [guide](../content/Guide.md#combine-a-format-a-formatter-and-a-culture) has the rules.

It never lists the properties of an unknown type. That would need reflection, which does not work with trimming, and
could print a value that nobody meant to show.

### 2. Borrow from `TextWriter` but do not derive from it

`TextWriter` has 56 virtual `Write` methods in .NET 11. Deriving from it would let a caller pass our writer to any
method that takes a `TextWriter`. Such a method sees only strings, so `$"{frame}"` arrives as the name of the type. Code
that writes its own Markdown or HTML would have it escaped. The gain is small and the public surface is large.

`ContentWriter` takes a `TextWriter` and has these members:

```csharp
public abstract class ContentWriter : IDisposable
{
    public ContentOptions Options { get; }
    public bool CloseOutput { get; init; } // false

    public void Write(string? text);
    public void Write(char character);
    public void Write(ReadOnlySpan<char> text);
    public void Write(char[]? text);
    public void Write(RichText text);
    public void Write(object? value);
    public void Write([InterpolatedStringHandlerArgument("")] ContentWriterHandler text);
    public void WriteFormat(FormattableString text);

    public void WriteLine(); // and one overload for each Write

    public void WriteHeading(int level, RichText text);
    public void WriteHeading(int level, [InterpolatedStringHandlerArgument("")] ContentWriterHandler text);
    public void WriteHeadingFormat(int level, FormattableString text);
    public void WriteBlock(Block block);
    public void WriteTable<TRow>(IEnumerable<TRow> rows, params ContentColumn<TRow>[] columns);

    protected abstract void WriteCore(Block block);
    public void Dispose();
}
```

- **Text is escaped.** `Write("<b>")` shows `<b>` in every format. Only `RawBlock` writes markup.
- **Line breaks are kept.** A single line break in Markdown or HTML joins two lines. So `WriteLine` ends a line with a
  hard break, and `Write` does the same for each line break in a string. One inside a `RichText` is escaped, because the
  text can hold values. `WriteLine()` on an empty line starts a new paragraph. A table or heading ends the open
  paragraph. A line break in a table cell, or in a value inside `$"..."`, does not start a new line. A terminal shows it
  as `\n`, as CommandLine does today.
- **A character, an array and a span are text, as a string is.** Without their overloads, C# and F# choose the one for
  `object`. A line feed then wrote nothing, and an array wrote `System.Char[]`. A character that the caller casts to
  `object` is still a value, so a formatter can describe it.
- **The overloads have priorities, so that C# calls still compile.** The string comes first, because a `null` fits an array
  too. The array and the span come next. The array needs its own overload because `Action<char[]> write = page.Write` does
  not compile with the span alone. The `object` comes last, because an `ArraySegment<char>` fits it as well as the span.
- **Text in pieces gives the same lines as the whole text.** A program that copies a file reads it in blocks, and a block
  can end between `\r` and `\n`. So a line feed at the start of a call completes a line break if the call before it ended
  with `\r`. Both must be the caller's own text. A carriage return from a value stays in the line as `\r`.
- **Values in `$"..."` use the culture of the options.** In C#, an [interpolated string handler][handler] receives each
  value. F# has none, and it rejects a method that has overloads for both `FormattableString` and a handler. So F# calls
  `WriteFormat`, `WriteLineFormat` and `WriteHeadingFormat`, and `Format` in place of `Text`. Give none of them an
  overload that takes an `object` or a `string`, because F# then chooses that one. F# can also call `Write` with `$"..."`,
  but the text is made first, in the invariant culture, and a `RichText` inside it loses its style.
- **A block has no options.** In C#, `new ParagraphBlock($"Mean {mean:F2}")` would make a `string` first, in the current
  culture. So `RichText` is itself a handler that accepts only strings and `RichText`. A number there does not compile,
  and the message says to use `options.Text`. This also covers list items, headings, cells, titles and notes. The first
  design had a handler on three blocks alone, and a number anywhere else followed the culture of the machine. A handler
  has to add each part to the text, so the first read of a `RichText` completes it. After that, adding a part throws.
- **The compiler still misses some strings.** C# makes `$"..." + "..."` and `known ? $"..." : "..."` into a `string`
  before anything converts it. `Render` takes an `object`, so there even a `$"..."` on its own becomes a `string`. The
  [guide](../content/Guide.md#keep-styles-and-cultures-in-text) shows the safe form beside each.
- **The methods with `Format` in their name are the strict ones.** They take a `FormattableString`, which a `string` never
  converts to. So both languages refuse a string that was made first. This is why F# has `WriteHeadingFormat`, although
  `WriteHeading(1, page.Options.Format $"...")` writes the same. A caller who forgets `Format` there gets no error.
- **A `FormattableString` in a variable is a value that keeps its parts.** `Write`, `Render`, `GetContent` and a place
  inside `$"..."` take it as an `object`. They ask the formatters and the provider's custom formatter for the whole text
  first, as for any value. Then they read its parts as `Format` does, because its own `ToString` would drop the styles.
- **There is no analyzer for the rest.** A trial one looked for a style, or a number or date that depends on the culture,
  in a `$"..."` that C# makes into a `string` in a call to this package. In 46 projects and 100 samples of this repository
  it found none outside the tests of this behavior. What it did find was meant as plain text, or held only a whole number.
  It cannot see F#, where the loss is easiest to miss, or a string that comes from a variable. A package that depends on
  nothing would also have to carry it. Look at this again if callers report lost styles in C#.
- **The protected member is not called `Render`.** Each writer has a static `Render` that takes any value. Inside that
  class, C# would choose the static method for `Render(block)`, and the block would not be written.
- **A line holds only inline content.** `$"The data: {frame}"` cannot put a table inside a sentence. In the trial it
  wrote the name of the type. Throw an exception that says to call `Write(frame)` instead. A value whose content is a
  single paragraph can go in a line.
- **Headings nest.** A type numbers its headings from 1. The writer adds the level of the last heading that the caller
  wrote. It stops at level 6, because Markdown and HTML have no deeper one.
- **`Dispose` ends the document.** It closes the open paragraph and, for a complete page, the page. It then flushes the
  `TextWriter` and leaves it open, as [PlotLayout.WriteSvg](../plot/src/Axiotypic.Plot/PlotLayout.cs) leaves its stream
  open.
- **Whoever creates an output closes it.** A caller can hand that job over with `CloseOutput = true`, for example when
  it creates the file in the same line. The writer then closes the output in `Dispose`, even if writing the end of the
  page fails. `XmlWriterSettings` has a
  [property with the same name and default](https://learn.microsoft.com/dotnet/api/system.xml.xmlwritersettings.closeoutput).
  The same rule covers images. The writer creates the stream for an image, so the writer closes it and the function that
  fills it does not.
- **`Save` takes a function, because `Dispose` cannot see an error.** `using` disposes of a writer after an error too, and
  that ends the page. In a trial, half a report had taken the place of a good one and ended with `</html>`. `Save` knows
  that the document is complete when the function returns. It then puts the new file in the place of the old one, after
  any images. The writer could have had a method to call at the end, but a caller who forgets it would lose the report.

### 3. Build the console writer ourselves

[Spectre.Console](https://spectreconsole.net/) is good at borders, prompts, progress and live displays. We need tables,
headings, lists and links. We already have the harder part of that in `DisplayText` and `TableText`, about 420 lines.

| Question | Our own writer | Spectre.Console 0.57.2 |
| --- | --- | --- |
| Escape character in a value | Shown as `\u001B` | Sent to the terminal by its `Text` type. The column was also out of line |
| Output with no terminal | No width limit | Width was -1, and a table came out as `…` until the program set a width |
| Size a table adds to a Native AOT program on Linux | 0.3 MB, for the trial version, which does less | 1.4 MB |
| Markdown and HTML | From the same content | Still to be written |
| Dependencies | None | Two packages, before version 1.0. [Release 0.55.0](https://github.com/spectreconsole/spectre.console/releases) lists breaking changes |
| Borders | None | Yes |

The CommandLine design [reached the same decision](https://github.com/axiotypic/axiotypic-dotnet/issues/177). A tool can
still use Spectre.Console. The `TableWriter` property shows how in the
[CommandLine guide](../commandline/src/Axiotypic.CommandLine/README.md#tables).

[Progress](../commandline/src/Axiotypic.CommandLine/README.md#show-progress) belongs to the command runner. It reads
counts on a separate thread, writes to standard error and clears the display before a result or a diagnostic. Its
terminal check is separate so that ordinary error messages keep their formatting.

The runner also supports a [confirmation question](../commandline/src/Axiotypic.CommandLine/README.md#ask-before-an-action)
on standard error. Each tool chooses whether a script must give explicit consent.

The cost to us is terminal support. Windows needs a call to
[`SetConsoleMode`](https://learn.microsoft.com/windows/console/console-virtual-terminal-sequences) before an older
console accepts escape sequences. If the call fails, write plain text. DataFrames and Plot also run in a browser, so mark
each member that needs a terminal as unsupported there.

The first version uses bold and underline but no color. It then needs no theme and does not depend on the background of
the terminal. Headings, titles and strong text are bold. Stressed text is underlined, because some terminals have no
italic, and so is a heading of level 1. A link shows its address after its text, as in plain text. If color comes later,
follow [`NO_COLOR`](https://no-color.org/).

### 4. Let each library describe its own types

`DataFrame` implements `IContentSource` itself, so `page.Write(frame)` works with nothing to register. DataFrames, Plot
and the others then depend on `Axiotypic.Content`.

The alternative is an adapter package for each library, such as `Axiotypic.Content.DataFrames`. It keeps the libraries
apart, but a program that forgets to register one prints the name of the type. All our packages already
[share one version](versioning.md#one-version), so the two cannot get out of step. The direct dependency has costs.
Every program that uses DataFrames carries one more package, even if it prints nothing. The package contracts of six
families change: CommandLine, Numerics (for DataFrames), Plot, Measurements, MachineLearning and Bayesian.

This is why `Axiotypic.Content` must depend on nothing. CommandLine brings in only System.CommandLine today, and would
add one small package.

### 5. Save what a terminal cannot show

A terminal shows the description of a figure and a link to a file:

```text
Response by dose
X from 0 to 5.5. Y from 1.2 to 5.3. layer-1 (Points), 12 rows.
/tmp/axiotypic-Xk2f9a/response-by-dose.html
```

- **Write an HTML page, not a bare SVG file.** The program that opens an `.svg` file differs between systems. An HTML
  page normally opens in the browser. `HtmlContentWriter` makes it, so it can also hold the description and the
  [tables](../plot/src/Axiotypic.Plot/README.md) behind the figure.
- **Always show the path.** Terminals use an escape sequence,
  [OSC 8](https://gist.github.com/egmontkob/eb114294efbcd5adb1944c9f3cb5feda), for links. A program cannot find out
  whether the terminal supports it, and the link does not work over SSH or from a container. The path is the visible
  text of the link. It stays on one line, even if that is wider than the terminal, because a line break would become
  part of a copy of the path.
- **Never open the browser.** The reader decides.
- **Save files only for a person at a terminal.** If the output is redirected, write the description alone. A pipeline
  should not leave files behind. A setting can turn files on or off in both cases. The directory that a caller chooses
  says where to save, and only that setting says when. So a directory alone saves nothing from redirected output.
- **Say that the file stays.** A figure can hold private data. The link must work after the program ends, so the program
  cannot delete the file. `Directory.CreateTempSubdirectory` makes a directory that only the user can read on Linux and
  macOS. The caller can choose another directory.
- **Carry on if the file cannot be saved.** The disk can be full or read-only, and nobody asked for the file. Write the
  description and the reason that there is no file, and remove any part of it. If the caller chose the directory, throw
  the error instead. An error while the figure is made is not about the file, so it always reaches the caller, as it
  does from the Markdown and HTML writers.

Markdown puts each image in a directory that the caller names and links to it. The writer has only a `TextWriter`, so it
cannot tell where the document is. The caller also gives the path to put in the links. For `docs/report.md` with images
in `docs/images`, that is `images`. With no directory, it writes the description. It does not embed the image, because
GitHub is [reported to remove](https://alexwlchan.net/notes/2024/how-to-render-svgs-on-github/) embedded SVG. HTML
embeds each image in its own `<img>` with the description as `alt` text, as the [drawing guide](drawing.md#svg) already
asks.

### 6. Never hide what is left out

- **Rows.** A type of unlimited size, such as a frame, shows its first and last rows, 20 in all by default. The table
  says how many rows are left out and where. `MaxRows` changes the limit, and `null` removes it. The writer never drops
  rows from a table that the caller built.
- **Columns.** On a terminal, wrap wide columns but keep short numeric entries together. If a frame still
  does not fit, leave out middle columns and say how many. The writer cannot tell a frame from any other table, so the
  frame marks its table as one that can lose columns. The writer never drops columns from a table without that mark. A
  column of `...` stands where the others were, and a note gives their number. A frame of 10,000 columns gave up to 2.8
  MB of text, so every writer also shows at most 100 columns of a table with that mark. `MaxColumns` changes the limit,
  and `null` removes it.
- **Digits.** Show at most six significant digits of a floating-point column, but never round away a digit before the
  decimal point. So 1234567.8 appears as `1234568`, not `1.23457E+06`. From 1E+15 up, use an exponent. Add a note if
  rounding changed any value that is shown. `MaxDigits` changes the limit, and `null` removes it. A number in a sentence
  keeps all its digits unless the caller gives a format, because a sentence has no place for the note.
- **Dates.** The invariant culture writes 8 December as `12/08/2026`, which many readers take for 12 August. With that
  culture and no format, write `2026-12-08`, and add the time as `09:00:00` if there is one. Any other culture uses its
  own form.
- **Missing values.** Write `NA` for a missing value, `NaN` for a number that is not one and `NULL` for a null string,
  as `SeriesValue` does. The three differ in DataFrames.
- **Value labels.** A column with value labels shows the stored values. A filter, a formula and a saved file all use
  those, and a value need not have a label. The numbers also stay aligned. A program that wants the labels can make a
  column of them.

### 7. Keep the order of the work apart from the order of the document

A program that fits a model knows whether sampling worked before it can calculate the findings, but the findings belong
at the top of the page. `ContentReport` shows each block when the program writes it and keeps the blocks by section:

```csharp
public sealed class ContentReport : IContentSource
{
    public ContentReport(RichText title, ContentWriter live);
    public ContentWriter AddSection(RichText heading);
    public RichContent ToContent(ContentOptions options);
}
```

- **A section is a `ContentWriter`,** so a caller learns no new calls. It passes each line on as soon as the line ends.
- **The report is content.** Any writer can write it, and `Save` and `Render` need no new overloads. The headings of a
  report inside another document nest below those of that document.
- **It keeps blocks and not values.** A value can change after the program writes it, and describing it can take long. The
  cost is that the options of the live writer apply to every document. A formatter on the Markdown writer, such as the one
  for Quarto above, does not reach a value in a report.
- **A block goes to the live view first.** If that fails, the document does not get the block. The caller sees one error
  and can carry on.
- **The live view can end early.** The sections then still take content, so a long calculation is not lost.
- **The caller deletes old images.** `MarkdownContentWriter.SaveWithImages` returns the files that the document uses. The
  library does not delete the others, because it cannot know who made them. This is a method of its own because a result
  from `Save` would break compiled callers, and F# warns about a result that nobody uses.

## Adapt the CLI library

Do this in two steps, so that the first breaks no caller.

1. **Add.** `ResultWriter<T>` gets a `Content` property beside `Text`, `Table` and `Json`. A tool that sets it supports
   `--output text`, `markdown` and `html` from one function. If it also sets `Text`, that writes the text format.
   `OutputFormat` gets `Markdown` and `Html`. CommandLine takes its table layout and escaping from `Axiotypic.Content`
   and drops its own copies. It already has a public `TableColumn<TRow>`, so the new one is `ContentColumn<TRow>`.
2. **Replace.** `Content` covers what `Text`, `Table`, `LineWriter` and `Table<TRow>` do. If one release shows that it
   does, remove them in one documented breaking change. `TableWriter` stays, because a tool needs it to use
   Spectre.Console. It then gets a `TableBlock` in place of a `Table`. `axiotypic-sql` is the only tool here that uses
   the members that go.

```csharp
var results = new ResultWriter<FileCount[]>
{
    Content = (counts, options) => RichContent.Create(TableBlock.Create(options, counts,
        new("File", count => count.File),
        new("Lines", count => count.Lines) { Alignment = CellAlignment.End })),
    Json = CounterJson.Default.FileCountArray,
};
```

These rules of the library stay:

- The whole result is ready before any of it is written.
- Redirected output is not wrapped or shortened. So `ResultWriter` sets `MaxRows`, `MaxColumns` and `MaxDigits` to
  `null` when the output is redirected, and a frame then writes every row, column and digit.
- A command writes to `InvocationConfiguration.Output`. `ConsoleContentWriter` uses terminal features only when that
  writer is `Console.Out` and is not redirected, so a test sees plain text. `ResultWriter` keeps the result in memory
  until it is ready, so the content writer never gets `Console.Out` itself. `ResultWriter` must check the real output,
  then pass on its width, its encoding and whether to use terminal features.
- Progress, warnings and messages go to standard error.

## Types to support first

| Type | Content |
| --- | --- |
| `DataFrame`, `ReadOnlyDataFrame` and series | Table, with the number of rows and columns |
| `DescriptiveStatistics<T>` | One row for each statistic |
| `Figure`, `Panel` and `PlotLayout` | Image, with the description from `WithDescription`, or else `PreparedFigure.Summary` |
| `SummaryTable` | One table, with every row and its own rule for digits |
| `ModelRanking` | One table. A warning for each score that is unreliable, and a note for each reason to doubt the order |
| `CalibrationReport` | A sentence for the verdict. One warning with the number of Pareto k warnings, and a table that lists them. A table of the largest contributions |
| `SamplingCheck` | A sentence that says whether it passed. A warning for each finding, and for each check that could not run. `MaxRows` limits the findings and never the missing checks |
| `BacktestReport` | Three tables, and its cautions as callouts |
| Regression fits | Coefficients with their errors, tests and intervals. A mixed model adds the standard deviations between groups, and a callout if it is singular |
| `CrossValidationResult` and `NestedValidationResult` | A row for each fold, then the mean and the pooled score. Nested validation adds the plan of each fold, and its threshold if tuned |
| `ShapResult` | The mean absolute SHAP value of each input, largest first |
| `Dag` | A Mermaid diagram in Markdown, a list of arrows elsewhere |
| `AdjustmentReport` | The verdict, and a callout for each finding |

`ToString()` on these types calls `TextContentWriter`, and the private layouts go. `ToString()` must not throw. So a
figure calls `TryPrepare`, and writes the problems as text if it has any. A trimmed program keeps the `ToString()` of
each type that it makes. So the one on a figure must not name the image, which would keep the default fonts too.

A figure in a page has the size of `Figure.WriteSvg` and invariant tick labels, whatever the culture of the options.
Its description is invariant too, and Plot cannot draw the numbers of some cultures, such as Persian. The culture
applies to the tables in `Data`. For another size or culture, write a `PlotLayout`.

Four points in the libraries need attention first:

- **`SeriesValue` writes every digit.** So a frame gives the table the number or date inside the value, through an
  internal method. The table then rounds it, writes it in the culture of the options and applies a formatter for its
  type, as for any other table. `SeriesValue` must not implement `IFormattable`. `Console.WriteLine(value)` passes the
  current culture to a value that has it. In a test with the German culture, a type that wrote `1.234` then wrote
  `1,234`.
- **`PreparedFigure.Summary` writes the exact value of each limit.** A limit of 1.2 appears as
  `1.1999999999999999555910790149937383830547332763671875`. That text is also the description inside each SVG file,
  which a screen reader reads aloud. For a limit that came from a `double`, write the shortest text that reads back as
  the same `double`, here `1.2`. A limit that comes only from integers or decimals, such as `4/15`, stays as it is,
  because the [plotting plan](plotting-plan.md) asks for an exact summary. Plot keeps a limit as a fraction without its
  source type, so stage 5 must add the type. The value alone does not show it, because the `long` 1152921504606846976
  also equals a `double`. Plot also calculates some limits. For the single value 1.2 they are a tenth to each side, and
  no `double` equals them. Round a limit that was calculated from `double` values to the nearest `double` first.
- **`PlotLayout` keeps its description private.** It holds the title and the description, or else the summary, for the
  SVG file. Its content reads them.
- **One default culture.** Content uses the invariant culture unless the caller chooses another, as CommandLine does.
  `ToString()` on `ModelRanking` and `BacktestReport` used the current culture until stage 2.
  `ToString(IFormatProvider)` stays, and uses the provider that it gets.

## Results of a trial

A throwaway program tested the design on 28 December 2026 against the source at `811bc2c`. It had a small model, three
writers and formatters for a data frame, descriptive statistics, a figure and a backtest report. It is not in the
repository. Stage 4 must reproduce these results from committed code.

| Check | Result |
| --- | --- |
| One description for each of the four types, written as text, Markdown and HTML | All three came out from the same content, with no branch on the destination |
| 200,000 random strings written as Markdown and read back with [Markdig](https://github.com/xoofx/markdig) 1.8.0 | The first attempt changed 1,804, because extensions give a meaning to `^` and other characters. After escaping those too, none changed |
| 50,000 random table cells, half of them code | Code with a backslash or a pipe failed until it used `<code>` in place of backticks. Then none failed |
| Two figures on one page as inline `<svg>` | The second showed the title of the first, because two files can [use the same names](drawing.md#svg) |
| The same two figures as `<img>` | Both correct. This plan does not need the [prefix for names](drawing.md#svg) |
| A script inside an SVG image, in Chromium | Ran when inline. Did not run inside `<img>` |
| Part of an HTML page with no stylesheet | Numbers lost their right alignment, so a part must carry that style itself |
| The C# and F# examples on this page | They compile. Stand-ins took the place of the new `ResultWriter<T>`, the graph and, in F#, the frame and figure |
| `fsi.AddPrinter` with a function on `IContentSource` | F# Interactive then shows the content of each value that has one, and leaves lists alone |

The trial has gaps. It used registered formatters rather than changes to the types. It did not test wrapping, consoles
that are not Unicode, nested headings, Windows or macOS, and nobody clicked a link in a real terminal.

## Safety

Most values come from data that somebody else may have written. Follow the
[coding standards](coding-standards.md#input-from-outside).

- **Terminal.** Escape control characters and characters that reverse the direction of text, as `DisplayText` does. There
  are two exceptions. A line break stays in text given to `Write`. An invisible direction mark (U+061C, U+200E or
  U+200F) stays where .NET puts it in a number or a date, as it does in Arabic, Hebrew, Persian and Urdu.
- **Markdown.** Escape every character that CommonMark, GitHub or Pandoc gives a meaning. Two spaces, a pipe or a line
  break in a value must not change the table around it. The trial also escaped characters that did not need it, such as
  the colon. The page looks right, but its source is harder to read, so stage 4 should escape those only where they
  matter.
- **Quarto.** It replaces a shortcode such as `{{< env HOME >}}` even inside code, so a value could put a file or an
  environment variable in the page. Write code that holds one as HTML, with a reference in place of the `<`.
- **Equations.** `Equation.Text` turns a name from data into TeX that shows it as it is. The Markdown writer makes its TeX
  from the tree, with each special character as a sign of its own, so a name cannot end the equation or start a command.
- **Equations on GitHub.** Pandoc finds the dollar signs first and leaves the TeX between them alone. GitHub reads the
  Markdown first and then looks for dollar signs, so it removes the backslash of `\_` or `\$`. The TeX has only commands
  that are words, which both read. An ordinary dollar sign gets an empty tag after it if a later one could end an equation.
- **Equations in Word and Typst.** Quarto has Pandoc translate the TeX for these. If Pandoc does not know a command, the
  reader sees the TeX of the whole equation. So each command must be one that Pandoc, MathJax, KaTeX and LaTeX all know.
- **HTML.** Encode all text and attributes. Put images in `<img>`, and write no script. A complete page also has a
  content security policy that blocks scripts and external images. Links can still lead to other pages.
- **Links.** Accept `http`, `https` and `mailto` from a caller, and refuse others such as `javascript`. Only the writer
  makes `file` links, and only to files that it saved. On Windows, a link to `file://server/share` can make the computer
  [try to sign in](https://learn.microsoft.com/windows-server/storage/file-server/smb-ntlm-blocking) to that server. So
  a file there gets no link, only its path.
- **File names.** Make them from the title, with only letters, digits and hyphens, and at most 60 characters. Use
  `figure` if that leaves nothing, and avoid names that Windows reserves, such as `con`. Add a number if the same
  document has used the name. Replace a file from an earlier run, so that a report does not leave more images each time.
  The documentation must say that the directory is for these files alone.
- **`RawBlock`.** The writer does not escape it. Its documentation must say so, and must say to escape any data in it
  for that format. The names in a Mermaid diagram are such data.

## Implementation

The [implementation plan](content-implementation-plan.md) has the order of the work, the public API and the check for
each stage. The [content stream](https://github.com/axiotypic/axiotypic-dotnet/issues/897) holds the tasks.

## Not now

- **Color and borders.**
- **Pictures inside the terminal.** Some terminals draw them, and
  [Drawing.Raster](../drawing/src/Axiotypic.Drawing.Raster/README.md) already makes the pixels.
- **Notebooks.** The [.NET Interactive repository](https://github.com/dotnet/interactive) was archived in April 2026.
  HTML and Markdown strings are what most notebook tools ask for, so an adapter can be small.
- **Word and PDF.** Pandoc and Quarto can convert the Markdown.
- **CSV.** The [data frames plan](data-frames-plan.md#where-the-code-belongs) has a reader and a writer for it.
- **A shared way to turn rows into a table.** `ElementSummary` and `ColumnDescription` might each declare their columns.
  Any list of them would then print as a table. Decide after stage 2 shows what the types have in common.

## Decisions

Accepting the plan settled the first seven of these choices. The others came later:

1. Each type describes its content once. A formatter on a writer covers the exceptions.
2. `ContentWriter` takes a `TextWriter` and does not derive from it.
3. We build the console writer and do not depend on Spectre.Console.
4. DataFrames, Plot and the other libraries depend on `Axiotypic.Content` directly, with no adapter packages.
5. At a terminal, a figure is saved without being asked. When the output is redirected, nothing is saved.
6. The summary of a figure shortens a limit that came from a `double`.
7. The family is `content`, the package is `Axiotypic.Content` and the writer is `ContentWriter`. The first idea was
   `ValueWriter`, but [`Axiotypic.Values`](../values/src/Axiotypic.Values/README.md) already uses "value" for validated
   types such as quantities.
8. Content asks the `FormatProvider` for an `ICustomFormatter`, as `string.Format` and `string.Create` do:
   - **Its place.** A value with a format goes to it before any formatter, because the caller chose the format for that
     value. A value without one goes to it after the formatters and the value's own content, in place of the usual text.
     Content never goes to it, unless it is also an `IFormattable` with a format. A `null` value never does.
   - **What `null` means.** The value has its usual text. `string.Format` does the same, but `string.Create` leaves the
     value out. A report must not lose a number.
   - **What it gets.** It gets the provider itself, because many custom formatters do nothing for any other object.
   - **Escaping.** Its text is like any other string. It can hold what somebody else wrote, so direction marks in it show
     as escapes.
   - **Rounding.** A table has no note about its cells, because it cannot tell whether the text lost digits. A column with
     a format has none either. The notes that a table writes itself never go to it.

   `ContentFormatters.With<T>` stays. It can return any content, and an `ICustomFormatter` gives only a string.
9. A review of three property names changed one of them:
   - **`TableBlock.OmittedRows` replaces `Omitted`.** A table can also lose columns, which `CanDropColumns` controls, so
     `table.Omitted.Count` did not say what it counts. The libraries that make long tables set this property, so many
     readers meet it. `Omitted` stays as an obsolete name for the same value until a release before 1.0.0 removes it.
   - **`ContentColumn<TRow>.Value` stays.** `TableBlock.Create` is its only reader here, and callers pass the function to
     the constructor without naming the property. The type of the property already shows that it is a function.
   - **`RawBlock.Otherwise` stays.** Few programs read it, and mostly to write a format of their own. A new name for the
     property alone would no longer match the constructor's `otherwise`, and a new name for both would break callers that
     write `otherwise: list`.

[handler]: https://learn.microsoft.com/dotnet/csharp/advanced-topics/performance/interpolated-string-handler
