# Implementing rich output in Axiotypic

The [design](content-plan.md) explains what `Axiotypic.Content` does and why. This plan puts the work in order, lists
the proposed API and gives each stage an exit test. For the current API, see the [guide](../content/Guide.md) and
[API baseline](../content/src/Axiotypic.Content/PublicAPI.Unshipped.txt).

| Stage | Deliverable | Depends on | Size |
| --- | --- | --- | --- |
| [1](#stage-1-print-a-value) | The content model, and writers for plain text and a terminal | Nothing | Large |
| [2](#stage-2-let-results-describe-themselves) | Frames, statistics, fits, summaries and scores as content | The model from 1 | Large |
| [3](#stage-3-rewrite-the-samples) | Samples that print results without formatting them by hand | 1 and 2, and 5 for some samples | Medium |
| [4](#stage-4-write-pages-and-files) | Markdown, HTML and saved figures | The model from 1 | Large |
| [5](#stage-5-figures-and-graphs) | A shorter summary of a figure, then figures and causal graphs as content | Nothing for the summary, and 4 for the rest | Medium |
| [6](#stage-6-tools-the-guide-and-the-site) | CommandLine, `axiotypic-sql`, the guide and a page on the site | 4, and 2 and 5 for the site | Large |
| [7](#stage-7-remove-the-old-commandline-members) | CommandLine without `Text`, `Table`, `LineWriter` and `Table<TRow>` | 6, and one release that has `Content` | Small |

The [content stream](https://github.com/axiotypic/axiotypic-dotnet/issues/897) holds the tasks, their checks and their
progress. Use [the workplan](workplan.md) for ownership and the rules for shared files. Sizes express relative effort.

Two parts can start at once: the content model in stage 1 and the shorter summary in stage 5. The stages show priority,
and stage 4 does not wait for stages 2 and 3.

## Why this order

**Samples come first.** The main aim is to make the samples, and what they print, easier to read. On 28 December 2026
the sample folders held 77 source files. Of those, 65 print something, 19 name the invariant culture and 14 align
columns by hand. Text at a terminal is enough to replace that code, so it comes before Markdown and HTML.

**Publication holds nothing up.** `Axiotypic.Content` is a package from its first pull request, because a published
library cannot depend on an unpublished one. Before 1.0.0 we can still
[change its API](versioning.md#breaking-changes-before-100), even after a release. Each change needs a note for callers,
so it is cheaper to find problems early. Stage 3 helps with that, because the samples are the first real use of the API.

**The check by hand holds nothing up either.** A person looks at real terminals after stage 4. We fix what that finds in
a later pull request.

## The API to build

These signatures compile. A throwaway library with these members, and one program in each of C# and F# that uses them,
ran on 28 December 2026 with SDK 11.0.101. Their bodies were stand-ins, so this shows that the calls resolve in both
languages and nothing more. Any stage can change a name or a member. It then changes this section in the same pull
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
    public int? MaxRows { get; init; }    // 20
    public int? MaxColumns { get; init; } // 100, for a table that has CanDropColumns
    public int? MaxDigits { get; init; }  // 6
    public ContentOptions WithoutLimits(); // a copy with the three limits set to null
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

public sealed class ParagraphBlock(RichText text) : Block
{
    public ImmutableArray<RichText> Lines { get; }
}

public sealed class ListBlock(ListKind kind, params RichText[] items) : Block;
public sealed class CodeBlock(string text, string? language = null) : Block;
public sealed class EquationBlock(string tex) : Block;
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
    public string MediaType { get; }
    public void WriteTo(Stream output);
}

public sealed class TableBlock(IEnumerable<TableHeading> columns, IEnumerable<IEnumerable<RichText>> rows) : Block
{
    public TableBlock(TableBlock table); // a copy, to set the properties below on a table from Create
    public static TableBlock Create<TRow>(ContentOptions options, IEnumerable<TRow> rows, params ContentColumn<TRow>[] columns);
    public RichText? Title { get; init; }
    public RichText? EmptyText { get; init; }
    public ImmutableArray<RichText> Notes { get; init; }
    public int? RoundedDigits { get; init; } // set by Create if a number lost digits, and the writer adds the note
    public OmittedRows? Omitted { get; init; } // where rows are left out, and how many
    public bool CanDropColumns { get; init; }
}

public sealed record TableHeading(RichText Text, CellAlignment Alignment = CellAlignment.Start);
public sealed record OmittedRows(int Index, long Count);

public sealed class ContentColumn<TRow>(string heading, Func<TRow, object?> value)
{
    public CellAlignment? Alignment { get; init; } // null sends a column of numbers to the end
    public string? Format { get; init; }
}

[InterpolatedStringHandler]
public sealed class RichText : IEquatable<RichText>
{
    public static RichText Empty { get; }
    public static RichText Strong(string text); // and an overload that takes RichText, as each of these four has
    public static RichText Emphasis(string text);
    public static RichText Code(string text);
    public static RichText Link(string text, Uri target);
    public static RichText Equation(string tex);
    public static RichText FromString(string text); // the same as the conversion
    public static RichText FromRuns(params TextRun[] runs);
    public ImmutableArray<TextRun> Runs { get; }
    public static implicit operator RichText(string text);
    public static RichText operator +(RichText left, RichText right);
    public static RichText Add(RichText left, RichText right); // the same as +
}

public sealed record TextRun(string Text, RunStyle Style = RunStyle.Plain, Uri? Target = null)
{
    public Equation? Equation { get; }
}

public sealed class Equation
{
    public static string Text(string text); // TeX that shows a name from data as it is
    public string Tex { get; }
    public override string ToString(); // plain text, such as beta[1]
}

public enum RunStyle { Plain, Strong, Emphasis, Code }
public enum ListKind { Bulleted, Numbered }
public enum CalloutKind { Note, Warning }
public enum CellAlignment { Start, End }
```

`HeadingBlock`, `ParagraphBlock` and `CalloutBlock` also take a `BlockTextHandler` in place of the `RichText`. It
accepts strings and `RichText` only, as the [design](content-plan.md#2-borrow-from-textwriter-but-do-not-derive-from-it)
asks. In the trial, a number in one stopped the build with an error that said to use `options.Text`. `RichText` later
became such a handler itself, so the same rule now holds wherever a caller gives text.

Two names differ from the first sketch:

- **`TableHeading`.** With both `ContentColumn` and `ContentColumn<TRow>`, F# chose the first and refused the call.
- **`RunStyle`.** `Axiotypic.Typography` already has a public `TextStyle`, and a program that draws a figure may import
  both.

`TableBlock.Create` never leaves out a row, whatever `MaxRows` says. Only a type of unlimited size reads `MaxRows`, and
it sets `Omitted`. A writer applies `MaxColumns`, because a terminal can also have to leave out columns.

Stage 1 added a few members to the first list. These four change how the types are used:

- **A copy of a table.** An object initializer cannot follow a call to `Create`, so nothing could give such a table a
  title. `new TableBlock(table) { Title = "Doses" }` can, and F# writes `TableBlock(table, Title = "Doses")`.
- **`RoundedDigits`.** If the note about rounding were one of the `Notes`, a caller who set `Notes` would lose it.
- **Alignment that follows the values.** Otherwise each sample would have to align its own columns, which stage 3 removes.
- **`ParagraphBlock.Lines`** in place of a single text. A paragraph from `WriteLine` has several lines, and a writer from
  outside the library needs to see them.

### Writers

The [design](content-plan.md#2-borrow-from-textwriter-but-do-not-derive-from-it) lists the members of `ContentWriter`.
F# also needs `WriteLineFormat`, which matches `WriteFormat`. A derived class can override `WriteEnd` to write what ends
the document, and `Dispose(bool)` to release what it owns. If the last write fails, only `Dispose(bool)` still runs.
`CloseOutput` is `false`, so a writer leaves its output open unless the caller asks it to close it. Each writer takes a
`TextWriter` and optional `ContentOptions`. Each has a static `Render(object? value, ContentOptions? options = null)`,
apart from `ConsoleContentWriter`. For a string, that would give the same text as `TextContentWriter`. The same three have
a static `Save`, which writes a file only if the whole document succeeds.

Stage 3 added `WriteTable`. Without it, each table in a sample needed `WriteBlock`, `TableBlock.Create` and the options
of the writer. It takes no title, because a heading can do that job.

```csharp
public sealed class TextContentWriter : ContentWriter
{
    public static void Save(string path, Action<TextContentWriter> write, ContentOptions? options = null);
}

public sealed class MarkdownContentWriter : ContentWriter
{
    public ImageFolder? Images { get; init; }
    public static void Save(
        string path, Action<MarkdownContentWriter> write, ImageFolder? images = null, ContentOptions? options = null);
}

public sealed record ImageFolder(string Directory, string LinkPath);

public sealed class HtmlContentWriter : ContentWriter
{
    public HtmlPage? Page { get; init; } // null for part of a page
    public static void Save(string path, HtmlPage? page, Action<HtmlContentWriter> write, ContentOptions? options = null);
}

public sealed record HtmlPage(string Title)
{
    public string Language { get; init; } // "en"
}

[UnsupportedOSPlatform("browser")]
public sealed class ConsoleContentWriter : ContentWriter
{
    public TerminalSettings Terminal { get; init; } // from the output, unless the caller sets it
    public SavedFiles Files { get; init; } // AtTerminal
    public string? FileDirectory { get; init; } // null for a temporary directory
}

public sealed record TerminalSettings
{
    public int? Width { get; init; }
    public Encoding? Encoding { get; init; } // null for the encoding of the writer's output
    public bool UsesEscapes { get; init; }
    [UnsupportedOSPlatform("browser")]
    public static TerminalSettings For(TextWriter output);
}

public enum SavedFiles { AtTerminal, Always, Never }
```

`TerminalSettings` is separate so that CommandLine can read it from the real output and give it to a writer that writes
to memory. A test can also describe a terminal without having one. `Width` is the most columns that a line can take.
`For` gives one less than the terminal has, because some terminals move to the next line as soon as a line is full.
`Encoding` can be `null`, so that a caller who sets only a width still has each character replaced that the output
lacks.

`Files` says when to save a figure and `FileDirectory` says where. For `AtTerminal`, settings with a width or escape
sequences are a terminal. So a tool that writes to memory with the settings of the real output still saves its figures.

## Stage 1. Print a value

Add `content/` with the [layout of a family](development.md#layout-of-a-family): `content/src/Axiotypic.Content`, test
projects for C# and F#, a README and `content/content.slnf`. Set `TrackPublicApi` and `RequireDocumentation` to `true`.
The library references no package and no other project. Add a [package contract](../eng/packages/README.md#add-a-family)
with one consumer, listed under `trimmedConsumers` and `browserConsumers`, so that CI publishes it with Native AOT and
for the browser. The solution file, the family table and the word list are
[shared files](workplan.md#files-that-several-streams-change).

### The model and plain text

- Build the types above, `ContentWriter` and `TextContentWriter`.
- Start from a copy of `DisplayText` and `TableText` in CommandLine, with their tests. Both copies exist until stage 6
  removes the first.
- Find the content of a value in the [order that the design gives](content-plan.md#1-describe-a-value-once).
- Write `\n` at the end of each line from `Render` and `ToString()`, on every system. The reports in Bayesian and
  Forecasting do that today, and a `StringWriter` on Windows would write `\r\n`. A writer that a caller gives a
  `TextWriter` uses its `NewLine`.
- Round floating-point values and write dates as the design [says](content-plan.md#6-never-hide-what-is-left-out).
- Refuse a link that is not `http`, `https` or `mailto` when the caller makes it, so that the error points at the
  caller's line.
- Close the output in `Dispose` only if `CloseOutput` is `true`. Do it once, and do it even if writing the end fails.

### A terminal

- Add `ConsoleContentWriter` and `TerminalSettings.For`. It reads the width and uses escape sequences only when the
  output is `Console.Out` and is not redirected. On Windows it calls `SetConsoleMode`, and it turns escape sequences off
  if that call fails. Elsewhere it turns them off if `TERM` is missing or is `dumb`.
- Share the layout with `TextContentWriter`, so that redirected output is the same.
- Write bold and underline, and wrap every line to the width, code too. Drop middle columns only from a table that allows
  it, and say how many.
- Replace a character that the encoding of the output cannot write, as `DisplayText` does today.
- Write the description of a figure. Stage 4 adds the saved file and its link.

Tests give the writer a `StringWriter` and a `TerminalSettings`, so they need no terminal.

**Exit test.** The examples in the design compile and print the expected text in both languages, on a machine set to
German too. Try each terminal width from 20 to 200 with tables that hold wide characters and long words. No line is
wider than the terminal while each column can have 10 characters, which is the least that CommandLine allows today. A
table that may lose columns fits at every width from 20. No escape character reaches the output from a value. The
consumer publishes with Native AOT, trimmed and for the browser with no warnings.

## Stage 2. Let results describe themselves

Each library is its own task, and they can go side by side. Each type implements `IContentSource`, and its `ToString()`
calls `TextContentWriter`. Say in the pull request how `ToString()` changes. If the family has a package contract, add
`Axiotypic.Content` to it.

- **DataFrames and Statistics.** `DataFrame`, `ReadOnlyDataFrame`, `Series`, `ReadOnlySeries` and
  `DescriptiveStatistics<T>`. Do not add the interface to `IReadOnlyDataFrame` or `IReadOnlySeries`. Both are public, so
  a new member would break every class outside the repository that implements them. The change also reaches the
  contracts whose consumers resolve DataFrames: Bayesian, MachineLearning, Measurements and Plot.
- **Read only the rows that the table shows.** Printing a frame of a million rows must cost the same as printing one of
  a thousand. The note about rounding covers the rows that are shown, because the others were not read.
- **Give `SeriesValue` an internal method that returns the number, date or text inside it.** `TableBlock.Create` then
  rounds and formats it. The first plan was a method that takes a format and a provider, but that would have repeated the
  rules for rounding and dates. Do not implement `IFormattable`, because that
  [changes what programs print today](content-plan.md#types-to-support-first).
- **Limit the columns.** Without a limit, a frame of 10,000 columns and 1,000 rows gave 1.5 MB of text with small
  integers and 2.8 MB with `double` values, on lines of up to 129,000 characters. So `MaxColumns` in `ContentOptions` is
  100. Each writer applies it to a table that has `CanDropColumns`, leaves out columns from the middle and says how many.
- **Regression.** `RegressionFit`, `RobustInference` and `MixedModelFit`. One table has the coefficients, with the
  columns of `RobustInference.ToDataFrame` apart from the method, which a note names. Other notes give the number of rows,
  the residual degrees of freedom and the level of the intervals. A mixed model has no residual degrees of freedom to
  report, so its note names Satterthwaite's method instead. It also has a table of the standard deviations between groups,
  and a callout if it is singular.
- **A number that a fit does not give.** Regression leaves out a column without a value in any row, and says why in a note
  or a warning. It never works out a statistic that the fit itself refuses or lacks.
- **Numbers on a narrow terminal.** The terminal writer never breaks a number across lines, because `7.01E-0` with a `6`
  below it reads as another number. The table of coefficients has `CanDropColumns`, since eight columns can be too many
  for 80 characters.
- **Bayesian.** `SummaryTable`, `ModelRanking`, `CalibrationReport` and `SamplingCheck`. Warnings become callouts.
  `SummaryTable` keeps its own rule for digits, which follows the Monte Carlo error, and does not use `MaxDigits`. Pass
  names as they are, because `PlanText.Escape` followed by a writer would escape them twice. `TableText` in Bayesian
  goes. A model can have thousands of quantities, so `MaxRows` limits the findings of `SamplingCheck` and the Pareto k
  warnings of `CalibrationReport`. Both count what they leave out, and `SamplingCheck` names every check that could not
  run. `SummaryTable` shows every row, as it did before.
- **Forecasting.** `BacktestReport`, with its cautions as callouts. Its private `AppendTable` goes.
- **MachineLearning.** `CrossValidationResult`, `NestedValidationResult` and `ShapResult`. Validation scores have a row
  for each fold and a column for each measure, because ten columns of folds do not fit 80 characters. The mean and the
  pooled score come below, and `MaxRows` never hides them. Nested validation adds the plan that each fold chose, and the
  threshold if the search tuned it. Notes say where a score is undefined, and that the scores of the folds are not
  independent.
- **Many measures.** The table of scores has `CanDropColumns`, so a terminal leaves out measures from the middle.
- **SHAP values.** A `ShapResult` can hold a value for every row and input, so the table shows the mean absolute value for
  each input, largest first. The base value is in a note, with the same limit on digits as the table.
- **Culture.** `ToString()` on `ModelRanking` and `BacktestReport` changes from the current culture to the invariant
  one, so correct its documentation. `ToString(IFormatProvider?)` still uses the current culture for `null`, as
  documented.

**Exit test.** For each type, a test checks that every number and warning is in the content, so a change of layout does
not hide a lost warning. A frame with missing values, `NaN`, null text, categories, dates and a million rows prints, and
the bytes allocated are within 1% of those for a thousand rows. `Console.WriteLine` of a `SeriesValue` prints the same
text as before under the invariant, German and Arabic (Saudi Arabia) cultures. A name with a pipe, a line break and
U+202E is escaped once. The private table layouts in Bayesian and Forecasting are gone.

## Stage 3. Rewrite the samples

Start with the three regression samples in Numerics. They are short, and they show whether the API is as easy to use as
we think. Change the API now if it is not. Then do the Bayesian samples, which hold most of the formatting code. The
Causal and Plot samples follow stage 5.

- Print each result with one call. Use a sentence for a single number and a table for several.
- Remove code that only sets a culture, aligns a column, repeats a heading or writes a separator.
- Keep the C# and F# samples alike, and let them print the same text.
- Keep the comments that explain the statistics. A shorter sample must not explain less.
- Update the README beside the sample if it describes the output.

**The tests read what the samples print.** `RegressionSampleTests` compares printed numbers with R to 1e-9, so those
samples print up to 15 digits. A reader does not need them. So compare a sample with its reference at the digits that it
shows. Before loosening a check, find the library test that makes the same comparison with the original tolerance, and
add one if there is none. No reference value may lose its strict check.

**Exit test.** No sample sets a culture in order to print, aligns a column or types a line of column headings. The pull
request shows the output of each sample before and after, and the number of lines in each program. Each strict
comparison that leaves a sample test is named beside the library test that now makes it.

## Stage 4. Write pages and files

**Work in `content/src/Axiotypic.Content` and its tests.**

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
- Compare the Markdown with GitHub's parser and Pandoc by hand when the escaping changes. Markdig does not show
  everything that they do. GitHub ends a table cell at a pipe inside backticks, and Markdig does not. Pandoc drops the
  last sign of a heading `C#` and makes a task of `\[x\]` in a list. GitHub's site also makes an emoji of `\:smile:` and
  a link of `https\://`, which its open source parser does not, so look at the page there too.
- Check Markdown with [Markdig](https://github.com/xoofx/markdig), a new package for tests only. It goes in
  `Directory.Packages.props`.

### Saved figures

- At a terminal, save a figure as an HTML page, with its description and the tables behind it. Use one temporary
  directory for each writer, and make it only when the first file needs it. Follow
  [the rules for saved files](content-plan.md#5-save-what-a-terminal-cannot-show), including the ones for a failure.
- Show the full path as the text of the link, on one line.

### A check by hand

The tests cannot show what a terminal does with the text. A person therefore checks Windows Terminal, the older Windows
console, a macOS terminal and the terminal in VS Code with one committed sample program. No other task waits for this.

### Exit test for stage 4

These pass from committed tests with fixed seeds:

- 200,000 random strings and 50,000 random table cells, half of them code, come back unchanged from Markdig. A table
  keeps its number of columns and rows for every one of those cells.
- 200,000 random strings come back unchanged from an HTML decoder, in text and in an attribute.
- A value holding `<script>`, a pipe, a line break, an escape character or U+202E changes nothing around it, in any
  format.
- Two figures on one page each keep their own title and description.
- Each cause of a failed save that a test can make gives the description and the reason, and leaves no partial file.

For each of the four terminals, the task for the check by hand records the version, a screenshot, and whether bold text,
the link and the path work.

## Stage 5. Figures and graphs

- **Shorten the limits in the summary of a figure.** Record whether a limit came from a `double`, and write the shortest
  text that reads back as the same one. The [design](content-plan.md#types-to-support-first) gives the rules for limits
  that Plot calculates and for exact ones. This needs no other task and improves the description in every SVG file, so
  it can start now.
- **Figures as content.** `Figure`, `Panel` and `PlotLayout` give an `ImageBlock` with the title and the description
  from `WithDescription`, or else the summary. `PlotLayout` keeps its title and description in private fields today, so
  let the content read them. `Figure` and `Panel` also give the tables behind the figure as `Data`, under `MaxRows`.
  A layer that draws the values it was given has no table. The outliers of a box plot have their own, because a cell with
  all of them has no limit.
- `ToContent` prepares the figure at once, so an invalid figure fails before anything is written. It leaves the layout
  until a writer asks for the image, because a text writer never does.
- `ToString()` on a figure never throws. It calls `TryPrepare` and writes the problems if there are any.
- **Causal graphs.** `Dag` gives a Mermaid diagram in Markdown and a list of arrows elsewhere. `AdjustmentReport` gives
  its verdict and a callout for each diagnostic. `Axiotypic.Content` is the first dependency of `Axiotypic.Causal`. The
  owner of the [causal stream](https://github.com/axiotypic/axiotypic-dotnet/issues/577) agreed to that.
- **Large graphs.** Mermaid 11 refuses a diagram of more than 500 arrows or 50,000 characters, so a larger graph is a list
  in Markdown too. `MaxRows` does not shorten the list, because a graph without some of its arrows makes other assumptions.
- **Names in a diagram come from data.** Give each variable an identifier that we make, such as `v0`, and put its name
  in a quoted label. Escape the quotation mark, the backtick, `<`, `>`, `&`, `#` and line breaks. A name of three
  backticks must not end the code block. That list is too short for Mermaid 11, which also reads settings such as
  `%%{init: ...}%%` inside a label, and Markdown such as `1. age`. So write the number of every character except ASCII
  letters and digits, and a space, hyphen or underscore between two of them.

**Exit test.** A limit of 1.2 appears as `1.2`, a limit of 4/15 stays `4/15`, and the `long` 1152921504606846976 keeps
every digit. For each limit from a `double`, the text reads back as the same `double`, over 100,000 random values.
`ToString()` on an invalid figure returns its problems. The list of arrows and the Mermaid text hold the same arrows,
for 1,000 random graphs with hostile names. A person confirms that GitHub draws one of them.

## Stage 6. Tools, the guide and the site

- **CommandLine.** Add `Content` to `ResultWriter<T>`, and `Markdown` and `Html` to `OutputFormat`, as the design
  [describes](content-plan.md#adapt-the-cli-library). Then remove its copies of `DisplayText` and `TableText`.
  `Axiotypic.Content` lets CommandLine see its internal layout and escaping with `InternalsVisibleTo`. DataFrames already
  does this for Bayesian and Plot, and [one version](versioning.md#one-version) for every package makes it safe. Rewrite
  the CommandLine sample to use `Content`.
- **HTML from a command.** `--output html` writes a complete page, because the usual use is `> report.html`. Its title
  is the first heading of the content, or else the name of the program.
- **Files.** Check for cancellation before saving a figure. If a later step fails or the command is canceled before the
  text is written, delete the figures already saved, so that the command leaves none.
- **`axiotypic-sql status`.** Add `--output` with `text`, `markdown`, `html` and `json`. Keep `--json` as another way to
  write `--output json`, and report an error if the two disagree.
- **The guide.** Show how to call the package from C#, F# and F# Interactive. Say who closes the output, where a figure
  is saved and that the file stays.
- **The site.** Add one page that shows a frame, a figure and a fit from a C# program and an F# script. CI compiles and
  runs both. Commit the Markdown and images that they write, and add a .NET test that runs them again and compares. The
  site includes the committed files, so the .NET tests do not need Quarto and the site build runs no example.

**Exit test.** The text and JSON of `axiotypic-sql status`, and every existing CommandLine test of text and tables, are
the same before and after. `axiotypic-sql status --output markdown` writes Markdown that Markdig reads as the expected
headings and tables. The consumers of CommandLine resolve `Axiotypic.Content` and `System.CommandLine` and nothing more.
Every example in the guide compiles in a test. The page builds with the
[checks of the site](documentation-site.md#checks), and changing a number in the example fails the .NET test.

## Stage 7. Remove the old CommandLine members

Wait until one release has had `Content`. Then check that `Content` covers each use of `Text`, `Table`, `LineWriter` and
`Table<TRow>` in the repository and in the CommandLine guide. If it does, remove them in one breaking change, and give
`TableWriter` a `TableBlock`. If it does not, record what is missing and keep them.

**Exit test.** The guide shows the new form for each example of the old one. A tool in the tests writes a table with
Spectre.Console through `TableWriter`, as the guide does today.

## What applies to every task

- Show C# and F# together, and test the public calls from both.
- A test never needs a terminal, a browser, the network, an installed font or a particular culture. A test that depends
  on the culture sets it.
- Compare exact text only where the output must not change. Elsewhere, check the content. Otherwise each change of
  layout breaks tests that have nothing to do with it.
- Record every public change in the [API baseline](../CONTRIBUTING.md#public-api-baselines).
- If the work shows that the design is wrong, change the [design](content-plan.md) in the same pull request.

## Risks

| Risk | What we do |
| --- | --- |
| The types in stage 2 suit text but not Markdown or HTML, because those writers come later | The trial wrote one description to all three. Stage 4 can start as soon as the model lands, and it can change a type |
| The API changes after a release | We accept that before 1.0.0, and give callers a note for each change |
| A sample test loses a strict check when the sample prints fewer digits | Each such check moves to a library test first |
| A release has escape sequences that show as text on an old console | Tests cover the switch. The check by hand follows, and the fix ships in the next release |
| A private figure stays in a temporary directory | Files are saved only at a terminal by default. The path is shown and the guide says that the file stays |
| A frame with thousands of columns gives very long text in a log or a debugger | Every writer shows [at most 100 columns](#stage-2-let-results-describe-themselves) of a table that can lose some |
| Moving layout out of CommandLine changes the output of a tool | Its existing tests must pass unchanged |
