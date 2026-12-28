# Implementing rich output in Axiotypic

The [design](content-plan.md) explains what `Axiotypic.Content` does and why. This plan puts the work in order, lists
the public API of the first package and gives each stage an exit test.

| Stage | Deliverable | Depends on | Size |
| --- | --- | --- | --- |
| [1](#stage-1-describe-a-value-and-write-it) | The content model and the text, Markdown and HTML writers, tried on three real types | Nothing | Large |
| [2](#stage-2-write-to-a-terminal) | The console writer and saved files | 1 | Medium |
| [3](#stage-3-publish-the-package-and-use-it-in-commandline) | Content in `BacktestReport`, the published package, and content in CommandLine and `axiotypic-sql` | 1 for the report, and 2 for the rest | Large |
| [4](#stage-4-frames-series-and-statistics) | Data frames, series and descriptive statistics | The package from 3 | Medium |
| [5](#stage-5-figures) | A shorter summary of a figure, then figures as content | Nothing for the summary. The package from 3 for the rest | Medium |
| [6](#stage-6-statistical-results) | Results from Bayesian and Regression | The package from 3 | Medium |
| [7](#stage-7-graphs-learning-and-the-site) | Causal graphs, Learning results and a page on the site | 1 for graphs, 3 for Learning, and 4 and 5 for the site | Medium |
| [8](#stage-8-remove-the-old-commandline-members) | CommandLine without `Text`, `Table`, `LineWriter` and `Table<TRow>` | 3, and one release that has `Content` | Small |

The [content stream](https://github.com/axiotypic/axiotypic-dotnet/issues/897) holds the tasks, their checks and their
progress. Use [the workplan](workplan.md) for ownership and the rules for shared files. Sizes express relative effort.

Two parts can start at once: the content model in stage 1 and the shorter summary in stage 5.

## Why this order

**The API is hard to change once it ships.** Even a new kind of block is a breaking change under the
[versioning policy](versioning.md#version-numbers). A published library cannot depend on an unpublished one, so the
first published library that writes content also publishes `Axiotypic.Content`. Two checks come before that:

1. Stage 1 describes a frame, a figure and a backtest report with formatters in a test project.
2. Stage 3 starts with `BacktestReport`. `Axiotypic.Forecasting` is not published, so it can use the new package while
   the API can still change. It is the first type to describe itself from inside its own library.

**The console writer comes before publication too.** It needs settings that the other writers do not, and CommandLine
passes those settings on.

## The API to build

These signatures compile. A throwaway library with these members, and one program in each of C# and F# that uses them,
ran on 28 December 2026 with SDK 11.0.101. Their bodies were stand-ins, so this shows that the calls resolve in both
languages and nothing more. Stage 1 can change a name or a member. It then changes this section in the same pull
request.

### Content

```csharp
public interface IContentSource
{
    RichContent ToContent(ContentOptions options);
}

public sealed class RichContent
{
    public static RichContent Empty { get; }
    public static RichContent Create(params Block[] blocks);
    public ImmutableArray<Block> Blocks { get; }
    public RichContent Add(params Block[] blocks);
    public RichContent Add(RichContent content);
    public RichContent Nest(int level = 1); // lowers each heading, for a part of a larger report
}

public sealed record ContentOptions
{
    public static ContentOptions Default { get; }
    public IFormatProvider FormatProvider { get; init; } // the invariant culture
    public ContentFormatters Formatters { get; init; }
    public int? MaxRows { get; init; }   // 20
    public int? MaxDigits { get; init; } // 6
    public RichText Text(string text);
    public RichText Text([InterpolatedStringHandlerArgument("")] OptionsTextHandler text);
    public RichText Format(FormattableString text); // for F#
    public RichContent GetContent(object? value);
}

public sealed class ContentFormatters
{
    public static ContentFormatters Empty { get; }
    public ContentFormatters With<T>(Func<T, ContentOptions, RichContent> format) where T : notnull;
}
```

- **`FormatProvider` is an `IFormatProvider`, not a `CultureInfo`.** `ModelRanking` and `BacktestReport` have a public
  `ToString(IFormatProvider?)`. A `NumberFormatInfo` is also an `IFormatProvider`, and it cannot become a `CultureInfo`.
- **A formatter gets options without itself.** So a formatter for `DataFrame` can add a heading and then call
  `options.GetContent(frame)` for the usual content. If its options still held the formatter, that call would never end,
  and a stack overflow stops the whole process. The cost is that the formatter does not apply to a value of the same
  type inside the first one.

### Blocks and text

```csharp
public closed class Block;

public sealed class HeadingBlock(int level, RichText text) : Block;
public sealed class ParagraphBlock(RichText text) : Block;
public sealed class ListBlock(ListKind kind, params RichText[] items) : Block;
public sealed class CodeBlock(string text, string? language = null) : Block;
public sealed class CalloutBlock(CalloutKind kind, RichText text) : Block;
public sealed class RawBlock(string mediaType, string markup, RichContent otherwise) : Block;

public sealed class ImageBlock(string description, ImageSource source) : Block
{
    public string? Title { get; init; }
    public RichContent Data { get; init; } // the tables behind a figure, for its saved page
}

public sealed class ImageSource
{
    public static ImageSource Svg(Action<Stream> write);
    public static ImageSource Png(Action<Stream> write);
}

public sealed class TableBlock(IEnumerable<TableHeading> columns, IEnumerable<IEnumerable<RichText>> rows) : Block
{
    public static TableBlock Create<TRow>(ContentOptions options, IEnumerable<TRow> rows, params ContentColumn<TRow>[] columns);
    public RichText? Title { get; init; }
    public RichText? EmptyText { get; init; }
    public ImmutableArray<RichText> Notes { get; init; }
    public OmittedRows? Omitted { get; init; } // where rows are left out, and how many
    public bool CanDropColumns { get; init; }
}

public sealed record TableHeading(RichText Text, CellAlignment Alignment = CellAlignment.Start);
public sealed record OmittedRows(int Index, long Count);

public sealed class ContentColumn<TRow>(string heading, Func<TRow, object?> value)
{
    public CellAlignment Alignment { get; init; }
    public string? Format { get; init; }
}

public sealed class RichText
{
    public static RichText Empty { get; }
    public static RichText Strong(string text);
    public static RichText Emphasis(string text);
    public static RichText Code(string text);
    public static RichText Link(string text, Uri target);
    public static RichText FromRuns(params TextRun[] runs);
    public ImmutableArray<TextRun> Runs { get; }
    public static implicit operator RichText(string text);
    public static RichText operator +(RichText left, RichText right);
}

public sealed record TextRun(string Text, RunStyle Style = RunStyle.Plain, Uri? Target = null);

public enum RunStyle { Plain, Strong, Emphasis, Code }
public enum ListKind { Bulleted, Numbered }
public enum CalloutKind { Note, Warning }
public enum CellAlignment { Start, End }
```

`HeadingBlock`, `ParagraphBlock` and `CalloutBlock` also take a `BlockTextHandler` in place of the `RichText`. It
accepts strings and `RichText` only, as the [design](content-plan.md#2-borrow-from-textwriter-but-do-not-derive-from-it)
asks. In the trial, a number in one stopped the build with an error that said to use `options.Text`.

Two names differ from the first sketch:

- **`TableHeading`.** With both `ContentColumn` and `ContentColumn<TRow>`, F# chose the first and refused the call.
- **`RunStyle`.** `Axiotypic.Typography` already has a public `TextStyle`, and a program that draws a figure may import
  both.

`TableBlock.Create` never leaves out a row, whatever `MaxRows` says. Only a type of unlimited size reads `MaxRows`, and
it sets `Omitted`.

### Writers

The [design](content-plan.md#2-borrow-from-textwriter-but-do-not-derive-from-it) lists the members of `ContentWriter`.
F# also needs `WriteLineFormat`, which matches `WriteFormat`. Each writer takes a `TextWriter` and optional
`ContentOptions`, and has a static `Render(object? value, ContentOptions? options = null)`.

```csharp
public sealed class TextContentWriter : ContentWriter;

public sealed class MarkdownContentWriter : ContentWriter
{
    public ImageFolder? Images { get; init; }
}

public sealed record ImageFolder(string Directory, string LinkPath);

public sealed class HtmlContentWriter : ContentWriter
{
    public HtmlPage? Page { get; init; } // null for part of a page
}

public sealed record HtmlPage(string Title)
{
    public string Language { get; init; } // "en"
}

[UnsupportedOSPlatform("browser")]
public sealed class ConsoleContentWriter : ContentWriter
{
    public TerminalSettings Terminal { get; init; } // from the output, unless the caller sets it
    public SavedFiles Files { get; init; }
    public string? FileDirectory { get; init; }
}

public sealed record TerminalSettings
{
    public int? Width { get; init; }
    public Encoding Encoding { get; init; }
    public bool UsesEscapes { get; init; }
    [UnsupportedOSPlatform("browser")]
    public static TerminalSettings For(TextWriter output);
}

public enum SavedFiles { AtTerminal, Always, Never }
```

`TerminalSettings` is separate so that CommandLine can read it from the real output and give it to a writer that writes
to memory. A test can also describe a terminal without having one.

## Stage 1. Describe a value and write it

Add `content/` with the [layout of a family](development.md#layout-of-a-family): `content/src/Axiotypic.Content`, test
projects for C# and F#, a README and `content/content.slnf`. Set `IsPackable` to `false`, and `TrackPublicApi` and
`RequireDocumentation` to `true`. The library references no package and no other project. The solution file, the family
table and the word list are [shared files](workplan.md#files-that-several-streams-change).

### The model and plain text

- Build the types above, `ContentWriter` and `TextContentWriter`.
- Start from a copy of `DisplayText` and `TableText` in
  [CommandLine](../commandline/src/Axiotypic.CommandLine/TableText.cs), with their tests. Both copies exist until stage
  3 removes the first.
- Find the content of a value in the [order that the design gives](content-plan.md#1-describe-a-value-once).
- Write `\n` at the end of each line from `Render` and `ToString()`, on every system. The reports in Bayesian and
  Forecasting do that today, and a `StringWriter` on Windows would write `\r\n`. A writer that a caller gives a
  `TextWriter` uses its `NewLine`.
- Round floating-point values and write dates as the design [now says](content-plan.md#6-never-hide-what-is-left-out).
- Refuse a link that is not `http`, `https` or `mailto` when the caller makes it, so that the error points at the
  caller's line.

### Markdown and HTML

- Escape text for each place it can appear: a paragraph, the start of a line, a table cell, a link, code and an HTML
  attribute.
- Write the whole of an image to memory before any part of its block. If the image fails, the document then has no
  half-written block.
- Name image files by the rules under [Safety](content-plan.md#safety).
- Give a complete HTML page a [content security policy](https://developer.mozilla.org/docs/Web/HTTP/Guides/CSP) that
  allows only its own styles and the images inside it. In Chromium, a page with
  `default-src 'none'; img-src data:; style-src 'unsafe-inline'` showed its figure and kept its alignment, and a script
  in the page did not run. This is a second barrier. Encoding the text is the first.
- Check Markdown with [Markdig](https://github.com/xoofx/markdig), a new package for tests only. It goes in
  `Directory.Packages.props`.

### Three real types

- In a test project, write formatters for `DataFrame`, `Figure` and `BacktestReport`, in C# and F#. Commit the text,
  Markdown and HTML that each gives, so that a reviewer can read the output and a later change shows as a difference.
- Add a [package contract](../eng/packages/README.md#add-a-family) with one consumer. List it under `trimmedConsumers`
  and `browserConsumers`, so that CI publishes it with Native AOT and for the browser. An unpublished library can have a
  contract.
- Settle the API. The owner reads the three types, the committed output and the public API file, and records the answer
  in the task.

### Exit test for stage 1

These pass from committed tests with fixed seeds:

- 200,000 random strings and 50,000 random table cells, half of them code, come back unchanged from Markdig.
- A table keeps its number of columns and rows for every one of those cells.
- 200,000 random strings come back unchanged from an HTML decoder, in text and in an attribute.
- A value holding `<script>`, a pipe, a line break, an escape character or U+202E changes nothing around it, in any
  format.
- Two figures on one page each keep their own title and description.
- The consumer publishes with Native AOT, trimmed and for the browser with no warnings.

## Stage 2. Write to a terminal

**Work in `content/src/Axiotypic.Content` and its tests.**

- Add `TerminalSettings.For`. It reads the width and uses escape sequences only when the output is `Console.Out` and is
  not redirected. On Windows it calls `SetConsoleMode`, and it turns escape sequences off if that call fails.
- Write bold and underline, and wrap to the width. Drop middle columns only from a table that allows it, and say how
  many.
- Replace a character that the encoding of the output cannot write, as `DisplayText` does today.
- Save a figure as an HTML page, with its description and the tables behind it. Use one temporary directory for each
  writer, and make it only when the first file needs it. Follow
  [the rules for saved files](content-plan.md#5-save-what-a-terminal-cannot-show), including the ones for a failure.
- Show the full path as the text of the link.

Tests give the writer a `StringWriter` and a `TerminalSettings`, so they need no terminal. They cannot show what a
terminal does with the text. A person therefore checks Windows Terminal, the older Windows console, a macOS terminal and
the terminal in VS Code by hand, with one committed sample program. That check is its own task, because it needs those
machines.

**Exit test.** Try each terminal width from 20 to 200 with tables that hold wide characters and long words. No line is
wider than the terminal while each column can have 10 characters, which is the least that CommandLine allows today. A
table that may lose columns fits at every width from 20. No escape character reaches the output from a value. Each cause
of a failed save that a test can make gives the description and the reason, and leaves no partial file. For each of the
four terminals the task records the version, a screenshot, and whether bold text, the link and the path work.

## Stage 3. Publish the package and use it in CommandLine

- **`BacktestReport`.** It implements `IContentSource`, and `ToString()` calls `TextContentWriter`. Its private
  `AppendTable` goes. `ToString()` changes from the current culture to the invariant one, so correct its documentation.
  `ToString(IFormatProvider?)` still uses the current culture for `null`, as documented.
- **Publication.** Set `IsPackable` to `true` and write the guide for the package. Show how to call it from C#, F# and
  F# Interactive, and say where a file is saved and that it stays.
- **CommandLine.** Add `Content` to `ResultWriter<T>`, and `Markdown` and `Html` to `OutputFormat`, as the design
  [describes](content-plan.md#adapt-the-cli-library). Then remove its copies of `DisplayText` and `TableText`.
  `Axiotypic.Content` lets CommandLine see its internal layout and escaping with `InternalsVisibleTo`. Numerics already
  does this for Bayesian and Plot, and [one version](versioning.md#one-version) for every package makes it safe.
- **HTML from a command.** `--output html` writes a complete page, because the usual use is `> report.html`. Its title
  is the first heading of the content, or else the name of the program.
- **Files.** Check for cancellation before saving a figure, so that a stopped command leaves none.
- **`axiotypic-sql status`.** Add `--output` with `text`, `markdown`, `html` and `json`. Keep `--json` as another way to
  write `--output json`, and report an error if the two disagree.

**Exit test.** The text and JSON of `axiotypic-sql status`, and every existing CommandLine test of text and tables, are
the same before and after. `axiotypic-sql status --output markdown` writes Markdown that Markdig reads as the expected
headings and tables. The consumers of CommandLine resolve `Axiotypic.Content` and `System.CommandLine` and nothing more.

## Stage 4. Frames, series and statistics

**Work in `numerics/src/Axiotypic.Numerics`.**

- Implement `IContentSource` on `DataFrame`, `ReadOnlyDataFrame`, `Series`, `ReadOnlySeries` and
  `DescriptiveStatistics<T>`. Do not add it to `IReadOnlyDataFrame` or `IReadOnlySeries`. Both are public, so a new
  member would break every class outside the repository that implements them.
- Read only the rows that the table shows. Printing a frame of a million rows must cost the same as printing one of a
  thousand.
- Give `SeriesValue` an internal method that takes a format and a provider. Do not implement `IFormattable`, because
  that [changes what programs print today](content-plan.md#types-to-support-first).
- Round floating-point columns only. Write integers, decimals and text in full. The note about rounding covers the rows
  that are shown, because the others were not read.
- Mark the table of a frame with `CanDropColumns`.
- Change `ToString()` on these types, and describe the change in the pull request. `DataFrame.ToString()` returns the
  name of the type today. `DescriptiveStatistics<T>` is a record and returns one line that C# makes from its properties.
- Add `Axiotypic.Content` to the contracts whose consumers resolve Numerics: Numerics, Bayesian, Learning, Measurements
  and Plot.

**Exit test.** A frame with missing values, `NaN`, null text, categories, dates and a million rows prints in all four
formats. The bytes allocated for a million rows are within 1% of those for a thousand. `Console.WriteLine` of a
`SeriesValue` prints the same text as before under the invariant, German and Arabic (Saudi Arabia) cultures.

## Stage 5. Figures

**Work in `plot/src/Axiotypic.Plot`.** These are two tasks in one project, so do them in order.

- **Shorten the limits in the summary.** Record whether a limit came from a `double`, and write the shortest text that
  reads back as the same one. The [design](content-plan.md#types-to-support-first) gives the rules for limits that Plot
  calculates and for exact ones. This needs no other task and improves the description in every SVG file, so it can
  start now.
- **Figures as content.** `Figure`, `Panel` and `PlotLayout` give an `ImageBlock` with the title and the description
  from `WithDescription`, or else the summary. `PlotLayout` keeps its title and description in private fields today, so
  let the content read them. `Figure` and `Panel` also give the tables behind the figure as `Data`, under `MaxRows`.
- `ToContent` prepares the figure at once, so an invalid figure fails before anything is written. It leaves the layout
  until a writer asks for the image, because a text writer never does.
- `ToString()` never throws. It calls `TryPrepare` and writes the problems if there are any.

**Exit test.** A limit of 1.2 appears as `1.2`, a limit of 4/15 stays `4/15`, and the `long` 1152921504606846976 keeps
every digit. For each limit from a `double`, the text reads back as the same `double`, over 100,000 random values. Two
figures on one HTML page are both correct. `ToString()` on an invalid figure returns its problems.

## Stage 6. Statistical results

- **Bayesian.** `SummaryTable`, `ModelRanking`, `CalibrationReport` and `SamplingCheck` implement `IContentSource`.
  Warnings become callouts. `SummaryTable` keeps its own rule for digits, which follows the Monte Carlo error, and does
  not use `MaxDigits`. Pass names as they are, because `PlanText.Escape` followed by a writer would escape them twice.
  `TableText` in Bayesian goes. `ModelRanking.ToString()` changes to the invariant culture, which is a change for
  callers of a published package.
- **Regression.** Nothing prints a fit today. The owner of the
  [statistical models stream](https://github.com/axiotypic/axiotypic-dotnet/issues/34) settles the layout before the
  code starts. The starting proposal is one table for the coefficients, with the columns of
  `RobustInference.ToDataFrame`, and notes for the number of rows, the residual degrees of freedom and the method for
  the errors.

**Exit test.** `Axiotypic.Bayesian.TableText` is gone. A variable name with a pipe, a line break and U+202E is escaped
once in every format. For each type, a test checks the content itself, so a change of layout does not hide a lost
warning. Every number in a table of coefficients equals the one that the fit returns, at the digits shown.

## Stage 7. Graphs, Learning and the site

- **Causal.** `Dag` gives a Mermaid diagram in Markdown and a list of arrows elsewhere. `AdjustmentReport` gives its
  verdict and a callout for each diagnostic. `Axiotypic.Causal` has no dependencies today, and this adds its first. The
  owner of the [causal stream](https://github.com/axiotypic/axiotypic-dotnet/issues/577) must agree to that.
- **Names in a diagram come from data.** Give each variable an identifier that we make, such as `v0`, and put its name
  in a quoted label. Escape the quotation mark, the backtick, `<`, `>`, `&`, `#` and line breaks. A name of three
  backticks must not end the code block.
- **Learning.** Start with the results of cross-validation and `ShapResult`. A `ShapResult` can hold a value for every
  row and input, so show the mean absolute value for each input, not the whole table. The owner of the
  [Learning stream](https://github.com/axiotypic/axiotypic-dotnet/issues/36) settles the layout.
- **The site.** Add one page that shows a frame, a figure and a fit from a C# program and an F# script. CI compiles and
  runs both. Commit the Markdown and images that they write, and add a .NET test that runs them again and compares. The
  site includes the committed files, so the .NET tests do not need Quarto and the site build runs no example.

**Exit test.** The list of arrows and the Mermaid text hold the same arrows, for 1,000 random graphs with hostile names.
A person confirms that GitHub draws one of them. The page builds with the
[checks of the site](documentation-site.md#checks), and changing a number in the example fails the .NET test.

## Stage 8. Remove the old CommandLine members

Wait until one release has had `Content`. Then check that `Content` covers each use of `Text`, `Table`, `LineWriter` and
`Table<TRow>` in the repository and in the CommandLine guide. If it does, remove them in one breaking change, and give
`TableWriter` a `TableBlock`. If it does not, record what is missing and keep them.

**Exit test.** The guide shows the new form for each example of the old one. A tool in the tests writes a table with
Spectre.Console through `TableWriter`, as the guide does today.

## What applies to every task

- Show C# and F# together, and test the public calls from both.
- A test never needs a terminal, a browser, the network, an installed font or a particular culture. A test that depends
  on the culture sets it.
- Compare exact text only for the three types of stage 1 and for the output that must not change. Elsewhere, check the
  content. Otherwise each change of layout breaks tests that have nothing to do with it.
- Record every public change in the [API baseline](../CONTRIBUTING.md#public-api-baselines).
- If the work shows that the design is wrong, change the [design](content-plan.md) in the same pull request.

## Risks

| Risk | What we do |
| --- | --- |
| The set of blocks turns out too small after it ships | Three real types first, then one library, then publication. `RawBlock` and formatters cover rare cases |
| Someone sees an escape sequence as text on an old console | Tests cover the switch. A person checks the four terminals before publication |
| A private figure stays in a temporary directory | Files are saved only at a terminal by default. The path is shown and the guide says that the file stays |
| A frame with thousands of columns gives very long text in a log or a debugger | Stage 4 measures a frame of 10,000 columns and proposes a limit if it needs one |
| Moving layout out of CommandLine changes the output of a tool | Its existing tests must pass unchanged |
