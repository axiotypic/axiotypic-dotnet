# Write results as text, Markdown and HTML

This guide shows how to print a result, write a report to a file and describe a type of your own with
`Axiotypic.Content`. Each example is in C# and in F#.

The package has three ideas:

- **Content** says what a value looks like, such as a heading, a table and a sentence. It does not say how to show it.
- **A writer** turns content into one format. There is one for plain text, a terminal, Markdown and HTML.
- **A value that describes itself** gives its own content, so you can pass it to any writer. A data frame does this, and
  so do the regression fits and other results of the Axiotypic packages. You can add it to
  [a type of your own](#describe-your-own-type).

In this guide:

- [Print a data frame](#print-a-data-frame)
- [Write a report](#write-a-report)
- [Keep styles and cultures in text](#keep-styles-and-cultures-in-text)
- [Save a page to a file](#save-a-page-to-a-file)
- [Save images beside a Markdown file](#save-images-beside-a-markdown-file)
- [Write a document for Quarto](#write-a-document-for-quarto)
- [Write figures as PNG images](#write-figures-as-png-images)
- [Open a figure from a terminal](#open-a-figure-from-a-terminal)
- [Show a report while the program runs](#show-a-report-while-the-program-runs)
- [Describe your own type](#describe-your-own-type)
- [Make a table from your own rows](#make-a-table-from-your-own-rows)
- [Write an equation](#write-an-equation)
- [Describe a type that you do not own](#describe-a-type-that-you-do-not-own)
- [Show a result while you explore](#show-a-result-while-you-explore)
- [Show content in F# Interactive](#show-content-in-f-interactive)
- [Choose the culture and the limits](#choose-the-culture-and-the-limits)
- [Choose when a value becomes text](#choose-when-a-value-becomes-text)
- [Write values that somebody else gave you](#write-values-that-somebody-else-gave-you)

## Print a data frame

A data frame is a table in memory. Each column has a name, and all its values have one type. Data frames are in
`Axiotypic.DataFrames`, which brings `Axiotypic.Content` with it. To add it to a project, see
[Install a package](../README.md#install-a-package).

One call to `Write` prints the frame:

```csharp
using Axiotypic.Content;
using Axiotypic.DataFrames;

DataFrame trial =
[
    Series.Create([5, 10, 20], name: "Dose"),
    Series.Create([9.5, 23.7, 41.25], name: "Response"),
];

using var page = new ConsoleContentWriter(Console.Out);
page.Write(trial);
```

```fsharp
open System
open Axiotypic.Content
open Axiotypic.DataFrames

let trial =
    DataFrame.Create(
        Series.Create([| 5; 10; 20 |], name = "Dose"),
        Series.Create([| 9.5; 23.7; 41.25 |], name = "Response")
    )

do
    use page = new ConsoleContentWriter(Console.Out)
    page.Write trial
```

```text
Dose  Response
----  --------
   5       9.5
  10      23.7
  20     41.25

3 rows and 2 columns.
```

- **Dispose of the writer.** It keeps a line until the line ends, and the end of a page until you dispose of it. `using`
  in C# and `use` in F# do that for you.
- **In an F# script, put `use` inside `do` or a function.** At the top level of a script, F# treats `use` as `let`. The
  end of your text is then missing.
- **A long frame shows its first and last rows,** 20 in all. The table says how many it leaves out.
- **A wide frame shows its first and last columns,** 100 in all. The table says how many it leaves out.
  [Choose the culture and the limits](#choose-the-culture-and-the-limits) says how to change both numbers.

`ConsoleContentWriter` fits the text to the terminal:

- **Styles.** Headings, titles and strong text are bold. Stressed text is underlined, and so is a heading of level 1. There
  is no color.
- **Width.** Long text and wide table columns wrap. The writer leaves short columns alone and keeps at least 10 terminal
  columns for each wide one. It keeps right-aligned numbers together when it recognizes them and they take at most 32
  columns. A data frame can drop middle columns to fit and says how many it dropped. A table can still be too wide.
- **Other output.** If the output is redirected, or is not `Console.Out`, there are no styles and nothing wraps. If a
  console on Windows refuses escape sequences, which are the codes for styles, the lines still wrap but have no styles.
- **A browser** has no terminal. The compiler reports a call to this writer from code for the browser.

The writer asks the console what it can show. To choose for yourself, for example in a test, set `Terminal`:
`new() { Width = 80, UsesEscapes = true }` in C#, or `TerminalSettings(Width = 80, UsesEscapes = true)` in F#. If your
program puts the text in memory first, use `TerminalSettings.For(Console.Out)`. The writer accounts for both the output
encoding and the terminal encoding when it measures text.

The examples below leave out the lines that import `Axiotypic.Content` and `Axiotypic.DataFrames`, and use the same `trial`.

## Write a report

Every writer has the same calls. This report is in Markdown:

```csharp
double[] responses = [9.5, 23.7, 41.25];

using var page = new MarkdownContentWriter(Console.Out);
page.WriteHeading(1, "Dose study");
page.WriteLine($"The {RichText.Strong("mean")} of {responses.Length} responses is {responses.Average():F1}.");
page.WriteLine("Each dose is in milligrams.");
page.Write(trial);
```

```fsharp
let responses = [ 9.5; 23.7; 41.25 ]
let mean = List.average responses
let strong = RichText.Strong "mean"

do
    use page = new MarkdownContentWriter(Console.Out)
    page.WriteHeading(1, "Dose study")
    page.WriteLineFormat $"The {strong} of {responses.Length} responses is {mean:F1}."
    page.WriteLine "Each dose is in milligrams."
    page.Write trial
```

```markdown
# Dose study

The **mean** of 3 responses is 24.8.\
Each dose is in milligrams.

| Dose | Response |
| ---: | ---: |
| 5 | 9.5 |
| 10 | 23.7 |
| 20 | 41.25 |

3 rows and 2 columns.
```

To change the format, change the class:

| Writer | Output |
| --- | --- |
| `TextContentWriter` | Plain text, for a log or a test |
| `ConsoleContentWriter` | Text for a terminal |
| `MarkdownContentWriter` | Markdown that GitHub and Quarto both read |
| `HtmlContentWriter` | Part of a web page, or [a complete one](#save-a-page-to-a-file) |

- **F# uses `WriteFormat`, `WriteLineFormat`, `WriteHeadingFormat` and `options.Format`** where C# uses `Write`,
  `WriteLine`, `WriteHeading` and `options.Text` with `$"..."`. With the C# names, F# makes the text before the writer sees
  it, so bold text inside it [loses its style](#keep-styles-and-cultures-in-text).
- **`RichText` is text with a style or a link.** Make it with `RichText.Strong`, `Emphasis`, `Code` or `Link`. It can also
  hold [an equation](#write-an-equation). For a bold number, call `RichText.Strong(page.Options.Text($"{mean:F1}"))` in
  C#, or `page.Options.Format` in F#.
- **`RichText` does not know the culture of the writer.** So in C# a number inside its `$"..."` does not compile, and the
  error says to use `options.Text`. This covers `RichText.Strong($"{mean:F1}")`, a list item, a table heading, a cell, a
  title and a note.
- **The compiler cannot check every string.** C# makes [some of them](#keep-styles-and-cultures-in-text) into a string
  first, and also a `$"..."` for a `string`, such as the heading of a `ContentColumn`. On a German machine a number in one
  gives `24,8`. Give each `$"..."` with a number in it to `options.Text`. Where the call needs a string, add `.ToString()`.
- **`WriteLine` ends a line, and the lines form one paragraph.** `EndParagraph()` ends it, and so do `WriteLine()` on an
  empty line and a heading, a table or any other block. A reader may not see the text before then.
  [Show a paragraph before a long calculation](#show-a-paragraph-before-a-long-calculation) says when.
- **Text can be a string, a character, an array of characters or a span,** such as a part of an array from `AsSpan`.
  All of them give the same result, and the writer copies the text before the call returns. You can write text in pieces
  of any size. A `\r\n` ends one line, even if its two characters are in different calls.
- **A character can also be a value,** which a [formatter](#describe-a-type-that-you-do-not-own) can describe. An array
  of characters as a value shows only the name of its type, unless it has a formatter. There are two ways to write a
  value:
  - **Inside `$"..."`, it stays on the line,** and a line feed shows as `\n`. Use `Write` or `WriteLine` in C#, and
    `WriteFormat` or `WriteLineFormat` in F#. With `Write $"..."`, F# makes a string first, so a line feed ends the line.
  - **Cast to `object`, or passed to `box` in F#,** it joins the line if it has no formatter. Content from a formatter
    starts on its own, as a new paragraph or block.
- **A table cannot go inside a line.** `$"The data: {trial}"` throws an exception that says to call `Write`.
- **To get a string,** call `Render` with one value, such as `MarkdownContentWriter.Render(trial)`. Every writer has it
  except `ConsoleContentWriter`, because a string has no terminal. For a `$"..."`, see the next section.

The [EveryBlock sample](samples/EveryBlock/README.md) writes each kind of block, such as a list, an equation and a warning.
The [TripTimes sample](samples/TripTimes/README.md) writes a data frame, a figure and a regression fit as Markdown.

## Keep styles and cultures in text

A `$"..."` can hold bold text, a link or a number. A writer keeps each style and link, and writes each number in the
culture of its options, but only if it gets the values. `Render` takes one value of any type, so both languages make a
`$"..."` into a string before the call. The styles and links are then gone. In C# the numbers have the culture of the
machine, and in F# the invariant culture.

To keep them, call `options.Text` in C# or `options.Format` in F#. Give the same options to `Render`. This writer uses
German numbers:

```csharp
using System.Globalization;

var options = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE") };
var dose = RichText.Strong("dose");
var protocol = RichText.Link("protocol", new Uri("https://example.com/protocol"));
var mean = 1.4567;

var html = HtmlContentWriter.Render(
    options.Text($"The {dose} in the {protocol} is {mean:F2} mg for ages < 65."), options);
Console.Out.Write(html);
```

```fsharp
open System.Globalization

let options = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo "de-DE")
let dose = RichText.Strong "dose"
let protocol = RichText.Link("protocol", Uri "https://example.com/protocol")
let mean = 1.4567

let html =
    HtmlContentWriter.Render(options.Format $"The {dose} in the {protocol} is {mean:F2} mg for ages < 65.", options)
Console.Out.Write html
```

```html
<p>The <strong>dose</strong> in the <a href="https://example.com/protocol">protocol</a> is 1,46 mg for ages &lt; 65.</p>
```

In C#, `WriteHeading` takes a `$"..."` as it is. In F#, use `WriteHeadingFormat`. With `WriteHeading`, F# would write
`The dose is 1.46 mg`, with no bold text.

```csharp
using var page = new MarkdownContentWriter(Console.Out, options);
page.WriteHeading(1, $"The {dose} is {mean:F2} mg");
```

```fsharp
do
    use page = new MarkdownContentWriter(Console.Out, options)
    page.WriteHeadingFormat(1, $"The {dose} is {mean:F2} mg")
```

```markdown
# The **dose** is 1,46 mg
```

The compiler sees some mistakes and not others. The table shows what happens to styles and cultures in the methods for
each language. In C# those are `Write`, `WriteLine`, `WriteHeading` and `options.Text`. In F# they are `WriteFormat`,
`WriteLineFormat`, `WriteHeadingFormat` and `options.Format`.

| You pass | In C# | In F# |
| --- | --- | --- |
| `$"..."` | Kept | Kept |
| `$"..." + $"..."` | Kept | Does not compile |
| `$"..." + "..."` | Lost, with no error | Does not compile |
| A `$"..."` from a variable with the type `string` | Lost, with no error | Does not compile |
| `known ? $"..." : $"..."`, or `if known then $"..." else $"..."` | Lost, with no error | Kept |
| The same with `"..."` as the last part | Lost, with no error | Does not compile |

- **To join or choose text,** make each part with `options.Text` or `options.Format`, such as
  `known ? options.Text($"{mean:F2} mg") : "none"`.
- **To let the C# compiler check,** call the F# methods from C#. They take a `FormattableString`, so they refuse every
  string in the table that C# would lose. Each needs a `$"..."` as it is.
- **A variable with the type `FormattableString` keeps its values.** So you can also pass it to `Write`, `WriteLine`,
  `Render` or `GetContent`, or put it inside another `$"..."` that keeps its values. It keeps its styles and links, and
  its numbers have the culture of the options. For a heading, use `WriteHeadingFormat`, because `WriteHeading` does not
  take one.
- **The methods with `Format` in their name read the string that you pass to them directly,** and ask no formatter about
  it. Every value inside a `$"..."` follows the [usual order](#combine-a-format-a-formatter-and-a-culture), and so does
  a `FormattableString` that you pass to another method. So a formatter for `FormattableString` describes `text` in
  `options.Format($"{text}")`, but not in `options.Format(text)`. It does not apply to `{text:x}` either, because a
  format comes before a formatter.

## Save a page to a file

This program saves a complete web page:

```csharp
HtmlContentWriter.Save("report.html", new HtmlPage("Dose study"), page =>
{
    page.WriteHeading(1, "Dose study");
    page.Write(trial);
});
```

```fsharp
HtmlContentWriter.Save(
    "report.html",
    HtmlPage "Dose study",
    fun page ->
        page.WriteHeading(1, "Dose study")
        page.Write trial
)
```

**An error never leaves half a report.** `Save` writes to a new file, and puts it in the place of `report.html` only after
your function returns. If something fails before then, `report.html` stays as it was and the error reaches your program.
`MarkdownContentWriter.Save` and `TextContentWriter.Save` do the same for their formats. If your function has to wait for
data, read [Wait for data while you save](#wait-for-data-while-you-save) first. Do not pass an `async` lambda to `Save`.

- **`HtmlPage` makes a complete page.** Its content security policy blocks scripts and external images. Links can still
  lead to other pages. Set `Language` on the `HtmlPage` if the content is not in English.
- **With `null` in place of the `HtmlPage`,** you get part of a page, with no stylesheet. Numbers still go to the right.
  Your stylesheet can use the classes `content-note`, `content-warning`, `content-table-notes` and `content-equation`.
- **Images are inside the page,** so it is one file.
- **The directory must exist.** If it does not, or if the old file cannot be written, `Save` fails before it calls your
  function.
- **While your function runs,** the new file is in the same directory, with a name that ends in `.tmp`. It stays there if
  the program is stopped from outside.
- **The file is the same on every system.** It is in UTF-8, and each line ends with `\n`.

**To write anywhere else,** make the writer yourself, as in [Write a report](#write-a-report). Whoever creates an output
closes it, so a writer leaves its output open and you can go on using `Console.Out` or a stream of your own. If you create
the output in the same line as the writer, nothing else can close it. Set `CloseOutput = true` to hand that job to the
writer. A writer that you dispose of after an error still ends the page. So what it wrote can look complete.

## Save images beside a Markdown file

An `ImageBlock` holds an image, a description for a reader who cannot see it, and a function that writes the image. Here
the function writes a small SVG drawing. For a figure from `Axiotypic.Plot`, pass `ImageSource.Svg(figure.WriteSvg)`.

The Markdown writer saves each image as a file and links to it. `ImageFolder` takes the directory for the files and the
path from the document to that directory.

```csharp
var figure = new ImageBlock("The response rises with the dose.", ImageSource.Svg(DrawResponse))
{
    Title = "Response by dose",
};

MarkdownContentWriter.Save(
    "docs/report.md",
    page =>
    {
        page.WriteHeading(1, "Dose study");
        page.Write(figure);
    },
    new ImageFolder("docs/images", "images"));

static void DrawResponse(Stream image) => image.Write(
    """
    <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 50">
      <path d="M5 45 95 5" stroke="black"/>
    </svg>
    """u8);
```

```fsharp
open System.IO

let drawResponse (image: Stream) =
    image.Write
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 50"><path d="M5 45 95 5" stroke="black"/></svg>"""B

let figure =
    ImageBlock("The response rises with the dose.", ImageSource.Svg drawResponse, Title = "Response by dose")

MarkdownContentWriter.Save(
    "docs/report.md",
    (fun page ->
        page.WriteHeading(1, "Dose study")
        page.Write figure),
    ImageFolder("docs/images", "images")
)
```

The file `docs/report.md` then has this text, and the drawing is in `docs/images/response-by-dose.svg`:

```markdown
# Dose study

**Response by dose**

![The response rises with the dose.](images/response-by-dose.svg)
```

- **The directories.** The writer makes `docs/images` if it does not exist. It does not make `docs`.
- **If your function fails,** the old images stay with the old document. Each new image waits beside its place, as the
  document does. A writer that you make yourself has the property `Images`, and it saves each image at once.
- **If a new file cannot take its place,** `Save` brings back the old images, and the old document stays. The error reaches
  your program. An old image that cannot come back stays in the directory, with a name that ends in `.tmp`.
- **Give each document its own directory for images.** The writer names files from image titles and replaces files with
  the same names. Two images with one title in the same document get two files.
- **Without `Images`,** the document has only the title and the description of each image.
- **In a GitHub comment,** text such as `#12` can still become a link to an issue.

### Keep the images of each run apart

The new images take their places one at a time, and the document takes its place last. Someone who reads the old document
at that moment can see a new image in it, or find one missing. If the program is stopped from outside then, the old
document stays like that.

Two saves with the same directory of images must not overlap, even if they are in different programs. If one of them
fails, it can bring back old images over the new ones of the other.

To avoid all of this, give each run a directory of its own:

```csharp
var run = $"{Guid.NewGuid():N}";
MarkdownContentWriter.Save(
    "docs/report.md", page => page.Write(figure), new ImageFolder($"docs/images/{run}", $"images/{run}"));
```

```fsharp
let run = Guid.NewGuid().ToString "N"
MarkdownContentWriter.Save(
    "docs/report.md",
    (fun page -> page.Write figure),
    ImageFolder($"docs/images/{run}", $"images/{run}")
)
```

The old document then links to its own images until the new document replaces it. The directories of earlier runs stay
until you delete them, and so does the directory of a run that fails.

## Wait for data while you save

**Do not give `Save` an `async` lambda.** C# accepts one without a warning, but the lambda returns at its first `await`
that has to wait. `Save` then takes the document to be complete, so half a report replaces the old one. What the lambda
writes later fails, and the error can end the program. F# does not accept `task { ... }` or `async { ... }` there. If
you start one and ignore it, the result is the same. `SaveWithImages`, `ImageSource.Svg` and `ImageSource.Png` have the
same limit.

If you can get all of the data first, await it and then call `Save`:

```csharp
static async Task SaveWhenReadyAsync(Task<DataFrame> loading)
{
    var trial = await loading;
    HtmlContentWriter.Save("report.html", new HtmlPage("Dose study"), page => page.Write(trial));
}
```

```fsharp
open System.Threading.Tasks

let saveWhenReady (loading: Task<DataFrame>) =
    task {
        let! trial = loading
        HtmlContentWriter.Save("report.html", HtmlPage "Dose study", (fun page -> page.Write trial))
    }
```

To wait in the middle of a document, use `SaveAsync`. It awaits your function before it ends the document. This program
loads the results of one site at a time, and saves them in three formats. Each save runs the function again, so the
results are loaded for each format:

```csharp
static async Task SaveSitesAsync(
    Func<string, CancellationToken, Task<DataFrame>> load, CancellationToken cancellationToken)
{
    await TextContentWriter.SaveAsync("sites.txt", WriteAsync, cancellationToken: cancellationToken);
    await MarkdownContentWriter.SaveAsync("sites.md", WriteAsync, cancellationToken: cancellationToken);
    await HtmlContentWriter.SaveAsync(
        "sites.html", new HtmlPage("Sites"), WriteAsync, cancellationToken: cancellationToken);

    async Task WriteAsync(ContentWriter page, CancellationToken token)
    {
        foreach (var site in new[] { "North", "South" })
        {
            page.WriteHeading(1, site);
            page.Write(await load(site, token));
        }
    }
}
```

```fsharp
open System.Threading
open System.Threading.Tasks

let saveSites (load: string -> CancellationToken -> Task<DataFrame>) (cancellationToken: CancellationToken) =
    let write (page: ContentWriter) (token: CancellationToken) =
        task {
            for site in [ "North"; "South" ] do
                page.WriteHeading(1, site)
                let! results = load site token
                page.Write results
        }

    task {
        do!
            TextContentWriter.SaveAsync(
                "sites.txt",
                (fun page token -> write page token),
                cancellationToken = cancellationToken
            )

        do!
            MarkdownContentWriter.SaveAsync(
                "sites.md",
                (fun page token -> write page token),
                cancellationToken = cancellationToken
            )

        do!
            HtmlContentWriter.SaveAsync(
                "sites.html",
                HtmlPage "Sites",
                (fun page token -> write page token),
                cancellationToken = cancellationToken
            )
    }
```

- **The old file stays until your function has finished.** If it fails, you get its exception when you await
  `SaveAsync`, and the old file and its images stay as they were.
- **Await `SaveAsync`.** Without that, your program can end before the file is complete, and nobody sees an error.
- **Check your calls to `Save`.** C# still accepts an `async` lambda there, although `SaveAsync` exists.
- **Pass the token on.** Your function gets the token that you gave to `SaveAsync`. A cancellation discards the new
  document, but only after your function has finished. So a function that ignores the token delays it.
- **Only an `await` in your function frees the thread.** Each method of the writer still does all of its work before it
  returns, such as to make an image or to write to the file. In a program with a window, a large table can still stop the
  window for that time. `SaveAsync` also keeps a thread busy while it ends the document and moves each file to its place.
- **Make one call to a writer at a time.** You can load two values at once, but write them one after the other.

An image comes from a function that has to write all of it before it returns. So await the bytes first, then give the
image a function that copies them. This program uses `SaveWithImagesAsync`, which also returns the path of each image,
as [`SaveWithImages`](#delete-the-images-of-an-earlier-report) does. If you do not need the paths, give the same
arguments to `MarkdownContentWriter.SaveAsync`:

```csharp
using System.Collections.Immutable;

static Task<ImmutableArray<string>> SavePhotoAsync(
    Func<CancellationToken, Task<byte[]>> download, CancellationToken cancellationToken) =>
    MarkdownContentWriter.SaveWithImagesAsync(
        "docs/photo.md",
        async (page, token) =>
        {
            var bytes = await download(token);
            var png = ImageSource.Png(image => image.Write(bytes));
            page.Write(new ImageBlock("The North site.", png) { Title = "North" });
        },
        new ImageFolder("docs/photos", "photos"),
        cancellationToken: cancellationToken);
```

```fsharp
open System.Threading
open System.Threading.Tasks

let savePhoto (download: CancellationToken -> Task<byte array>) (cancellationToken: CancellationToken) =
    MarkdownContentWriter.SaveWithImagesAsync(
        "docs/photo.md",
        (fun page token ->
            task {
                let! bytes = download token
                let png = ImageSource.Png(fun image -> image.Write bytes)
                page.Write(ImageBlock("The North site.", png, Title = "North"))
            }),
        ImageFolder("docs/photos", "photos"),
        cancellationToken = cancellationToken
    )
```

The new images wait for your function too. They take their places after it has finished, and the document follows them.

## Write a document for Quarto

[Quarto](https://quarto.org/) turns Markdown into a web page, a PDF or a Word file. It shows a callout, which is a note
or a warning, in a box of its own. Set `Callouts` to write each `CalloutBlock` in the form that Quarto reads:

```csharp
using var page = new MarkdownContentWriter(Console.Out) { Callouts = CalloutForm.Quarto };
page.WriteBlock(new CalloutBlock(CalloutKind.Warning, "The sample is small."));
```

```fsharp
do
    use page = new MarkdownContentWriter(Console.Out, Callouts = CalloutForm.Quarto)
    page.WriteBlock(CalloutBlock(CalloutKind.Warning, "The sample is small."))
```

```markdown
::: {.callout-warning}
The sample is small.
:::
```

GitHub has another form, so choose the one for the place where people read the document:

| `Callouts` | Start of a note | On GitHub | In Quarto |
| --- | --- | --- | --- |
| `Quotation`, the default | `> **Note:**` | A quotation | A quotation |
| `GitHub` | `> [!NOTE]` | An alert | A quotation that starts with `[!NOTE]` |
| `Quarto` | `::: {.callout-note}` | Text, with the marks | A callout |

**Wide columns need no setting.** If a line of a table is longer than 72 characters, Quarto gives each column a share of
the page. The share comes from the number of dashes under the heading. For such a table, the writer sets that number from
the text in the column, so that a column of long text gets more room. GitHub ignores the number.

## Write figures as PNG images

A figure from `Axiotypic.Plot` becomes an SVG image, and some tools need PNG. A formatter is a function that
[changes how a type looks](#describe-a-type-that-you-do-not-own). This one uses `Axiotypic.Drawing.Raster` to make a PNG
image of each figure:

```csharp
using Axiotypic.Drawing.Raster;
using Axiotypic.Plot;

var options = new ContentOptions
{
    Formatters = ContentFormatters.Empty.With<Figure>((figure, inner) =>
    {
        var image = (ImageBlock)figure.ToContent(inner).Blocks[0];
        var png = ImageSource.Png(stream => PngWriter.Write(figure.Layout().Picture, stream, scale: 2));
        return RichContent.Create(new ImageBlock(image.Description, png) { Title = image.Title, Data = image.Data });
    }),
};

var panel = Plots.Points([5, 10, 20], [9.5, 23.7, 41.25]);
var chart = Figure.Single(panel).WithTitle("Response by dose").WithDescription("The response rises with the dose.");

MarkdownContentWriter.Save(
    "report.qmd",
    page =>
    {
        page.Write(chart);
        page.WriteBlock(new CalloutBlock(CalloutKind.Note, "Each dose is in milligrams."));
    },
    new ImageFolder("images", "images"),
    options,
    CalloutForm.Quarto);
```

```fsharp
open Axiotypic.Drawing.Raster
open Axiotypic.Plot

let options =
    ContentOptions(
        Formatters =
            ContentFormatters.Empty.With<Figure>(fun figure inner ->
                let image = figure.ToContent(inner).Blocks[0] :?> ImageBlock
                let png =
                    ImageSource.Png(fun stream -> PngWriter.Write(figure.Layout().Picture, stream, scale = 2.0))
                RichContent.Create(ImageBlock(image.Description, png, Title = image.Title, Data = image.Data)))
    )

let panel = Plots.Points([| 5; 10; 20 |], [| 9.5; 23.7; 41.25 |])
let chart = Figure.Single(panel).WithTitle("Response by dose").WithDescription "The response rises with the dose."

MarkdownContentWriter.Save(
    "report.qmd",
    (fun page ->
        page.Write chart
        page.WriteBlock(CalloutBlock(CalloutKind.Note, "Each dose is in milligrams."))),
    ImageFolder("images", "images"),
    options,
    CalloutForm.Quarto
)
```

The file `report.qmd` then has this text, and the image is in `images/response-by-dose.png`:

```markdown
**Response by dose**

![The response rises with the dose.](images/response-by-dose.png)

::: {.callout-note}
Each dose is in milligrams.
:::
```

- **The scale** is the number of pixels for each unit of the figure. The figure here is 640 units wide, so the image is
  1280 pixels wide. A larger scale gives a sharper image and a larger file.
- **The page** is the default one for a figure, 640 by 480. A chart that chooses its own size can need more room, such as
  a SHAP chart with many inputs. The writer then throws a `PlotException`. Give such a chart
  [a formatter of its own](../learning/src/Axiotypic.MachineLearning.Explainability.Plot/README.md#change-how-a-report-shows-these-charts)
  as well.
- **The last argument of `Save`** is the form of the callouts. `SaveWithImages`, which helps you
  [delete the images of an earlier report](#delete-the-images-of-an-earlier-report), has the same argument.

## Open a figure from a terminal

A terminal cannot show a figure. So at a terminal `ConsoleContentWriter` saves a web page with the figure, its title, its
description and the tables behind it. Then it writes the path of the page. With no settings, the page goes in a new
temporary directory. This example chooses the directory, and saves the page even if the output is redirected:

```csharp
using var page = new ConsoleContentWriter(Console.Out)
{
    Files = SavedFiles.Always,
    FileDirectory = "figures",
};
page.Write(figure);
```

```fsharp
do
    use page = new ConsoleContentWriter(Console.Out, Files = SavedFiles.Always, FileDirectory = "figures")
    page.Write figure
```

```text
Response by dose
The response rises with the dose.
/home/ann/figures/response-by-dose.html
```

Open the page in a browser. The path is also a link, if the terminal supports links. Over SSH or from a container, copy
the file to your own computer first. The path stays on one line, even on a narrow terminal, so that you can copy it. The
writer never opens the page.

If the output has no links and cannot show the path exactly, the text has an address such as
`file:///home/zo%C3%AB/x.html` instead. This happens if the encoding lacks a character of the path. A browser opens the
address, and in .NET `new Uri(address).LocalPath` gives the path. A page on a Windows network share has no such address,
so its path can then show `?` for a character.

**In Visual Studio Code,** the link opens the HTML source of the page in an editor. To see the figure, choose **Open in
Integrated Browser** above the source, or paste the path into a browser.

**The file stays.** It must still open after your program ends, so the writer does not delete it. A figure can hold
private data, so delete the file when you no longer need it.

To save no files, set `Files` to `Never`. The text then has only the title and the description:

```csharp
using var page = new ConsoleContentWriter(Console.Out) { Files = SavedFiles.Never };
page.Write(figure);
```

```fsharp
do
    use page = new ConsoleContentWriter(Console.Out, Files = SavedFiles.Never)
    page.Write figure
```

| `Files` | When the writer saves a figure |
| --- | --- |
| `AtTerminal`, the default | Only if the text goes to a terminal. `FileDirectory` does not change this |
| `Always` | Also if the output is redirected or in memory |
| `Never` | Not at all |

- **The temporary directory.** Each writer makes one, when it saves its first figure. On Linux and macOS only you can
  read it. If it cannot hold the file, the text gives the reason in place of the path, and your program carries on.
- **A directory of your own.** Use it for these files alone, because the writer replaces a file from an earlier run that
  has the same name. If the writer cannot save a file there, it throws the error.
- **An error while the figure is made** always reaches your program.
- **If you set `Terminal`,** settings with a width or escape sequences count as a terminal. In a test, also set `Files`
  to `SavedFiles.Never`.

## Show a report while the program runs

A long calculation gives its results one at a time, and a reader at the terminal wants each one as soon as it is ready.
That order seldom suits a document. A program checks its data before it can calculate the findings, for example, but the
findings belong at the top of the page.

`ContentReport` keeps the two orders apart. It takes a title and a writer for the live view, which is usually the
terminal. `AddSection` returns a section, which has the same calls as any other writer. Here the program writes the first
section last, and then adds a warning to the second:

```csharp
using var live = new ConsoleContentWriter(Console.Out);
var report = new ContentReport("Dose study", live);
var findings = report.AddSection("Findings");
var checks = report.AddSection("Checks");

checks.WriteLine($"All {trial.RowCount} rows have a response.");
findings.WriteLine("The response rises with the dose.");
findings.Write(figure);
checks.WriteBlock(new CalloutBlock(CalloutKind.Warning, "The sample is small."));

HtmlContentWriter.Save("report.html", new HtmlPage("Dose study"), page => page.Write(report));
```

```fsharp
do
    use live = new ConsoleContentWriter(Console.Out)
    let report = ContentReport("Dose study", live)
    let findings = report.AddSection "Findings"
    let checks = report.AddSection "Checks"

    checks.WriteLineFormat $"All {trial.RowCount} rows have a response."
    findings.WriteLine "The response rises with the dose."
    findings.Write figure
    checks.WriteBlock(CalloutBlock(CalloutKind.Warning, "The sample is small."))

    HtmlContentWriter.Save("report.html", HtmlPage "Dose study", (fun page -> page.Write report))
```

The live view has each part in the order in which the program wrote it. This is the text if the output is redirected. At
a terminal, the path of the figure follows its description:

```text
Dose study
==========

Checks
------

All 3 rows have a response.

Findings
--------

The response rises with the dose.

Response by dose
The response rises with the dose.

Checks (continued)
------------------

Warning: The sample is small.
```

The page in `report.html` has `Findings` and then `Checks`, each with one heading.

- **Any writer takes the report.** Call `Write` with it, as with any other value, in the function that you give to `Save`.
- **At a terminal, the live view shows a line as soon as the line ends.** For another live writer, see
  [the next part](#show-a-paragraph-before-a-long-calculation). To show something only in the live view, write to `live`
  itself.
- **A section with no content appears nowhere,** so you can add every section at the start.
- **Headings.** The title has level 1 and a section has level 2. Start your own headings in a section at level 3.
- **A value describes itself once,** with the options of the live writer. The document then has the same numbers and the
  same rows. A formatter that you give only to the writer of the document does not change them. That writer still
  [decides the layout and the limit on columns](#choose-when-a-value-becomes-text). It also adds counts of its own, such
  as `(2,980 rows not shown)`, so give it the same `FormatProvider` as the live writer.
- **You can save more than once.** Save after each long step, and an error in a later one leaves you the last report.
- **If the live writer throws an error for a block,** the document does not get that block either.
- **A call to another section can get the error,** because a live writer of HTML or Markdown keeps a paragraph until it
  ends. That call writes nothing, and the open line of its section is lost too. So write the whole line again, with the
  text from each earlier `Write`. A save ends the open line of each section, so it can get the error and lose a line in
  the same way.
- **After you dispose of `live`,** the sections still take content, and only the document gets it.

### Show a paragraph before a long calculation

A writer does not give all its text to the output at once. The format decides how long the writer keeps it:

| What the program wrote | Text and terminal | Markdown and HTML |
| --- | --- | --- |
| Part of a line | Keeps it | Keeps it |
| A complete line | Writes it | Keeps it until the paragraph ends |
| The end of the paragraph | Writes it | Writes it |

`EndParagraph()` ends the line and the paragraph. The output can have a buffer too, as a `StreamWriter` does, so flush it
afterwards:

```csharp
using var output = new StreamWriter("progress.md");
using var page = new MarkdownContentWriter(output);

page.WriteLine("The data has 3 rows.");
page.Write("The fit starts now.");
page.EndParagraph();
output.Flush();

// The fit runs here, and a reader of the file can already see the first paragraph.

page.Write("The fit is complete.");
```

```fsharp
open System.IO

do
    use output = new StreamWriter("progress.md")
    use page = new MarkdownContentWriter(output)

    page.WriteLine "The data has 3 rows."
    page.Write "The fit starts now."
    page.EndParagraph()
    output.Flush()

    // The fit runs here, and a reader of the file can already see the first paragraph.

    page.Write "The fit is complete."
```

The file `progress.md` then has this text:

```markdown
The data has 3 rows.\
The fit starts now.

The fit is complete.
```

- **If no paragraph is open, `EndParagraph()` does nothing.** You can call it before every long step.
- **`WriteLine()` ends the paragraph if the current line is empty.** Otherwise it ends only the line, and a second call
  ends the paragraph.
- **To flush the output alone never changes the document.** An open line or paragraph stays open, and the writer still
  keeps it. So a writer has no `Flush` of its own. To show all the text, it would have to end your paragraph.
- **In a report, call `EndParagraph()` on the section,** and flush the output of the live writer.
- **Before you write a message to `live` itself,** end the paragraph of the section. Then end the message with
  `live.EndParagraph()` before you return to the section. In another order, the end of the section's paragraph can split
  your message in two.
- **`Save` shows nothing until your function returns,** so the example makes the writer itself.

### Delete the images of an earlier report

A Markdown report links to image files. If a new report has fewer figures than the last one, the old files stay beside
it. `SaveWithImages` does the same as `Save` and returns the path of each image that the document uses, so a program can
delete the others:

```csharp
static void SaveReport(ContentReport report)
{
    var images = MarkdownContentWriter.SaveWithImages(
        "docs/report.md", page => page.Write(report), new ImageFolder("docs/images", "images"));

    if (Directory.Exists("docs/images"))
    {
        foreach (var old in Directory.GetFiles("docs/images").Except(images))
        {
            File.Delete(old);
        }
    }
}
```

```fsharp
open System.IO

let saveReport (report: ContentReport) =
    let images =
        MarkdownContentWriter.SaveWithImages(
            "docs/report.md",
            (fun page -> page.Write report),
            ImageFolder("docs/images", "images")
        )

    if Directory.Exists "docs/images" then
        for old in Directory.GetFiles "docs/images" |> Seq.except images do
            File.Delete old
```

For the report above, `docs/report.md` then has this text:

```markdown
# Dose study

## Findings

The response rises with the dose.

**Response by dose**

![The response rises with the dose.](images/response-by-dose.svg)

## Checks

All 3 rows have a response.

> **Warning:** The sample is small.
```

- **This deletes every other file in the directory,** so use the directory for the images of this document alone.
- **Give both calls the directory in the same form.** Each path starts with the directory that you gave to
  `ImageFolder`. If one call has `docs/images` and the other has its full path, no two paths are equal and the program
  deletes the new images too.
- **The writer makes the directory with the first image.** Without the call to `Directory.Exists`, a report that has never
  had an image throws an exception.

## Describe your own type

Implement `IContentSource`. Its one method returns the content as a list of blocks, such as a heading and a paragraph:

```csharp
internal sealed class DoseSummary(string drug, double mean, double lower, double upper) : IContentSource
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
                ParagraphBlock(options.Format $"Mean {mean:F2}, 90%% interval {lower:F2} to {upper:F2}.")
            )
```

Every writer can now write it:

```csharp
using var page = new ConsoleContentWriter(Console.Out);
page.WriteHeading(1, "Results");
page.Write(new DoseSummary("Aspirin", 12.345, 10, 14.5));
```

```fsharp
do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteHeading(1, "Results")
    page.Write(DoseSummary("Aspirin", 12.345, 10, 14.5))
```

```text
Results
=======

Aspirin
-------

Mean 12.35, 90% interval 10.00 to 14.50.
```

- **Number the headings from 1.** The writer puts them below the last heading that the caller wrote. Here `Aspirin` gets
  level 2, so its line is `-` and not `=`.
- **For text with values in it, use `options.Text` in C# and `options.Format` in F#.** The options hold the culture, and
  a block does not know it. In C#, `new ParagraphBlock($"Rows {count}")` with a number does not compile, and the error
  says to use `options.Text`.

## Make a table from your own rows

`WriteTable` writes a table from any list. Each column has a heading and a function that gives its value:

```csharp
(string Name, int Patients, double Mean)[] sites = [("North", 12, 24.816667), ("South", 9, 19.5)];

using var page = new ConsoleContentWriter(Console.Out);
page.WriteTable(
    sites,
    new("Site", site => site.Name),
    new("Patients", site => site.Patients),
    new("Mean", site => site.Mean));
```

```fsharp
let sites =
    [ {| Name = "North"; Patients = 12; Mean = 24.816667 |}; {| Name = "South"; Patients = 9; Mean = 19.5 |} ]

do
    use page = new ConsoleContentWriter(Console.Out)

    page.WriteTable(
        sites,
        ContentColumn("Site", _.Name),
        ContentColumn("Patients", _.Patients),
        ContentColumn("Mean", _.Mean)
    )
```

```text
Site   Patients     Mean
-----  --------  -------
North        12  24.8167
South         9     19.5

Some numbers are rounded to 6 significant digits or to a whole number.
```

For a title or notes, or to put a table in the content of [your own type](#describe-your-own-type), make the block first.
`TableBlock.Create` takes the options, because the table shows its numbers in their culture:

```csharp
using var page = new ConsoleContentWriter(Console.Out);
var table = TableBlock.Create(page.Options, sites, new("Site", site => site.Name), new("Mean", site => site.Mean));
page.WriteBlock(new TableBlock(table) { Title = "Response by site" });
```

```fsharp
do
    use page = new ConsoleContentWriter(Console.Out)
    let table = TableBlock.Create(page.Options, sites, ContentColumn("Site", _.Name), ContentColumn("Mean", _.Mean))
    page.WriteBlock(TableBlock(table, Title = "Response by site"))
```

```text
Response by site

Site      Mean
-----  -------
North  24.8167
South     19.5

Some numbers are rounded to 6 significant digits or to a whole number.
```

- **Alignment.** A column of numbers, possibly with empty cells, goes to the right. Set `Alignment` to choose.
- **Digits.** By default, the table rounds `double`, `float` and `Half` values to six significant digits. Below 1E+15 in
  magnitude it rounds at most to a whole number. If rounding would give infinity, the value keeps its digits. The table
  says when rounding changes a value. Set `Format` on the column to choose another format, which also
  [comes before a formatter](#combine-a-format-a-formatter-and-a-culture). A number in a sentence keeps all its digits
  unless you give a format.
- **Empty cells.** A `null` leaves the cell empty.
- **Many columns.** The table keeps them all. Set `CanDropColumns` on the `TableBlock` to treat it like the table of a
  data frame. It then shows at most 100 columns, and fewer if a terminal is too narrow for them.

## Write an equation

Write an equation once and each writer shows it in its own format. You write it in TeX, the language that LaTeX uses for
mathematics. There `_` starts a subscript, `\beta` is a Greek letter and `\text{...}` holds ordinary words.

An `EquationBlock` is an equation on its own line. `RichText.Equation` makes one that goes inside a sentence, a list item,
a table cell or any other text. This function uses both. The name of the predictor could come from the data, so it goes
through `Equation.Text`:

```csharp
public static void WriteModel(ContentWriter page, string predictor, double slope)
{
    var name = Equation.Text(predictor);
    page.WriteLine("The model of a test score is:");
    page.WriteBlock(new EquationBlock($$"""\text{score}_i = \beta_0 + \beta_1 {{name}}_i + \varepsilon_i"""));
    page.WriteLine($"The slope {RichText.Equation(@"\beta_1")} is {slope:F1} points for each hour.");
}
```

```fsharp
let writeModel (page: ContentWriter) predictor (slope: float) =
    let name = Equation.Text predictor
    let symbol = RichText.Equation @"\beta_1"
    page.WriteLine "The model of a test score is:"
    page.WriteBlock(EquationBlock $$"""\text{score}_i = \beta_0 + \beta_1 {{name}}_i + \varepsilon_i""")
    page.WriteLineFormat $"The slope {symbol} is {slope:F1} points for each hour."
```

`MarkdownContentWriter` puts TeX between dollar signs, which GitHub and Quarto both draw as an equation:

```csharp
using var page = new MarkdownContentWriter(Console.Out);
WriteModel(page, "hours_slept", 2.4);
```

```fsharp
do
    use page = new MarkdownContentWriter(Console.Out)
    writeModel page "hours_slept" 2.4
```

```markdown
The model of a test score is:

$${\text{score}}_ {i} = \beta_{0} + \beta_{1} {\text{hours}\underline{\phantom{n}}\text{slept}}_ {i} + \varepsilon_{i}$$

The slope $\beta_{1}$ is 2.4 points for each hour.
```

A terminal and a text file cannot draw an equation. `ConsoleContentWriter` and `TextContentWriter` use words and brackets:

```text
The model of a test score is:

score[i] = beta[0] + beta[1] hours_slept[i] + epsilon[i]

The slope beta[1] is 2.4 points for each hour.
```

`HtmlContentWriter` gives MathML, the part of HTML for mathematics. Firefox, Safari, and Chrome and Edge from version 109
show it without a script:

```html
<p>The model of a test score is:</p>
<p class="content-equation"><math display="block"><msub><mtext>score</mtext><mi>i</mi></msub><mo>=</mo><msub><mi>β</mi><mn>0</mn></msub><mo>+</mo><msub><mi>β</mi><mn>1</mn></msub><msub><mtext>hours_slept</mtext><mi>i</mi></msub><mo>+</mo><msub><mi>ε</mi><mi>i</mi></msub></math></p>
<p>The slope <math><msub><mi>β</mi><mn>1</mn></msub></math> is 2.4 points for each hour.</p>
```

An equation can have these parts. The last column is what plain text shows:

| What | TeX | Text |
| --- | --- | --- |
| Subscript | `x_i`, `x_{i+1}` | `x[i]`, `x[i + 1]` |
| Superscript | `x^2`, `x^{n+1}` | `x^2`, `x^(n + 1)` |
| Fraction | `\frac{a}{b+c}` | `a / (b + c)` |
| Root | `\sqrt{x}`, `\sqrt[3]{x}` | `sqrt(x)`, `x^(1 / 3)` |
| Sum | `\sum_{i=1}^{n} x_i` | `sum[i = 1 to n] x[i]` |
| Greek letter | `\beta`, `\varepsilon`, `\Sigma` | `beta`, `epsilon`, `Sigma` |
| Function | `\log x`, `\max_i x_i` | `log x`, `max[i] x[i]` |
| Function with your own name | `\operatorname{logit}(p)` | `logit(p)` |
| Words | `\text{hours slept}` | `hours slept` |
| Arithmetic | `a + b - c / d`, `\times`, `\cdot`, `\pm` | `a + b - c/d`, `*`, `*`, `+/-` |
| Comparison | `=`, `<`, `>`, `\ne`, `\le`, `\ge`, `\approx` | `=`, `<`, `>`, `!=`, `<=`, `>=`, `~=` |
| Relation | `\sim`, `\propto`, `\in`, `\to` | `~`, `proportional to`, `in`, `->` |
| Other sign | `\infty`, `\ldots`, `\cdots` | `infinity`, `...`, `...` |

Brackets, braces as `\{` and `\}`, the bars of `|x|`, `\mid` for the bar in `p(y \mid x)`, and the signs `, ; : . !` also
work.

- **Anything else is an error.** `RichText.Equation(@"\hat{x}")` throws an `ArgumentException`. Its message starts with
  `An equation cannot have the command \hat at position 1.` No writer leaves out a part that it does not know.
- **A name or other text from data goes through `Equation.Text`.** It gives TeX that shows the text as it is. Without it,
  the name `hours_slept` would get a subscript, and most names would show as separate letters.
- **A number needs the invariant culture in C#.** C# makes `$"..."` into a string with the culture of the machine, and TeX
  reads the comma of `2,4` as the end of an item in a list. Write
  `FormattableString.Invariant($$"""y = {{intercept:F2}} + {{slope:F2}} x""")`. F# always writes a period.
- **The two dollar signs in `$$"""..."""`** make single braces part of the TeX, so only `{{name}}` is a value. If the
  compiler refuses several braces in a row, put a space between them. TeX ignores it.
- **An ordinary dollar sign** in other text stays a dollar sign, also beside an equation.
- **Some signs look different in Markdown.** GitHub, Quarto and Word have no command in common for `$`, `%`, `&` and `#`.
  In the name of a variable, `&` becomes ∧, the sign for "and" in logic, and `#` becomes a musical sharp. `$` is an S with
  a line through it, and `%` is made of two small circles and a slash.
- **GitHub does not draw an equation inside a link.** It shows the TeX there. Put the equation beside the link.
- **Large signs on a web page** need a font for mathematics. Windows and macOS have one. On Linux, install one such as
  STIX Two Math if the sign of a sum looks too small.

## Describe a type that you do not own

You cannot add `IContentSource` to a type from .NET or from another package. Give the writer a formatter instead. A
formatter is a function that returns the content of a value of one type. This one shows a `TimeSpan` in minutes:

```csharp
var formatters = ContentFormatters.Empty.With<TimeSpan>((time, inner) =>
    RichContent.Create(new ParagraphBlock(inner.Text($"{time.TotalMinutes:F1} min"))));

using var page = new ConsoleContentWriter(Console.Out, new ContentOptions { Formatters = formatters });
page.WriteLine($"The longest visit took {TimeSpan.FromSeconds(750)}.");
```

```fsharp
let formatters =
    ContentFormatters.Empty.With<TimeSpan>(fun time inner ->
        RichContent.Create(ParagraphBlock(inner.Format $"{time.TotalMinutes:F1} min")))

do
    use page = new ConsoleContentWriter(Console.Out, ContentOptions(Formatters = formatters))
    page.WriteLineFormat $"The longest visit took {TimeSpan.FromSeconds 750L}."
```

```text
The longest visit took 12.5 min.
```

Without the formatter, the line has `00:12:30`. A value can go inside a line or a table cell if its content is one
paragraph of one line.

A formatter comes before the content that the value gives itself. So it can also change a type that already describes
itself. Call `GetContent` to get the usual content, and add to it:

```csharp
var formatters = ContentFormatters.Empty.With<DataFrame>((frame, inner) =>
    inner.GetContent(frame).Add(new ParagraphBlock("Source: the 2026 trial.")));

using var page = new ConsoleContentWriter(Console.Out, new ContentOptions { Formatters = formatters });
page.Write(trial);
```

```fsharp
let formatters =
    ContentFormatters.Empty.With<DataFrame>(fun frame inner ->
        inner.GetContent(frame).Add(ParagraphBlock "Source: the 2026 trial."))

do
    use page = new ConsoleContentWriter(Console.Out, ContentOptions(Formatters = formatters))
    page.Write trial
```

```text
Dose  Response
----  --------
   5       9.5
  10      23.7
  20     41.25

3 rows and 2 columns.

Source: the 2026 trial.
```

- **Only this writer uses the formatter.** Another writer can have other options.
- **Several formatters.** `With` returns a larger set and leaves the first one as it was. If two formatters fit a value,
  the last one that you added wins.
- **Headings.** If you put a heading above the usual content, call `Nest()` on that content to lower its own headings.

### Combine a format, a formatter and a culture

Three things can change the text of a number or a date: a format such as `N2`, a formatter, and the `FormatProvider` in
the options. Here a formatter replaces the numbers that are missing, and the options ask for German numbers:

```csharp
using System.Globalization;

var german = new ContentOptions
{
    FormatProvider = CultureInfo.GetCultureInfo("de-DE"),
    Formatters = ContentFormatters.Empty.With<double>((number, inner) =>
        double.IsNaN(number) ? RichContent.Create(new ParagraphBlock("not measured")) : inner.GetContent(number)),
};

using var page = new ConsoleContentWriter(Console.Out, german);
page.WriteLine($"Without a format: {1234.5} and {double.NaN}.");
page.WriteLine($"With a format: {1234.5:N2} and {double.NaN:N2}.");
```

```fsharp
open System.Globalization

let german =
    ContentOptions(
        FormatProvider = CultureInfo.GetCultureInfo "de-DE",
        Formatters =
            ContentFormatters.Empty.With<float>(fun number inner ->
                if Double.IsNaN number then
                    RichContent.Create(ParagraphBlock "not measured")
                else
                    inner.GetContent number)
    )

do
    use page = new ConsoleContentWriter(Console.Out, german)
    page.WriteLineFormat $"Without a format: {1234.5} and {Double.NaN}."
    page.WriteLineFormat $"With a format: {1234.5:N2} and {Double.NaN:N2}."
```

```text
Without a format: 1234,5 and not measured.
With a format: 1.234,50 and NaN.
```

The writer uses the first of these that applies to the value:

1. **The format that you give for this one value,** in `{value:N2}` or as the `Format` of a column. This step needs a value
   that is an `IFormattable`, such as a number, a date or an `enum`, or [a format of your own](#add-a-format-of-your-own).
   Any other value ignores the format and goes to the next step. An empty format counts as none, and so does a width
   alone, as in `{value,8}`.
2. **A formatter for its type,** the last one added first. `Write(object?)`, `GetContent` and a column without a `Format`
   start here, because they have no format.
3. **The content that the value gives itself.**
4. **Its text.** A number or a date has the form that the `FormatProvider` gives.

The rules in more detail:

- **The culture applies with each of the others.** It sets the form of a number in step 1 and in step 4. A formatter gets
  it in its options, so use `inner.Text($"{number:N2}")` there, or `inner.Format` in F#, and not `ToString`.
- **The order of the formatters matters, and not how specific their types are.** A formatter for `object` that you add
  after one for `double` also gets each `double`. Add the general one first.
- **A formatter can ask for the usual content of its own value.** Its `inner` options hold every other formatter but not
  itself, so `inner.GetContent(number)` goes to the formatters before it and then to steps 3 and 4. It never calls the
  same formatter again.
- **A string or a `RichText` that you pass to `Write` or `WriteLine` does not go to a formatter.** Each has its own
  overload, which adds the text as it is. This matters only for a formatter that fits them, such as one for `object` or
  `string`. To use it, cast the value to `object`, or use `box` in F#. Inside `$"..."` and in a table, they do go to it.
- **A formatter for `double` replaces the rounding in a table.** The cell shows what the formatter returns, and
  `inner.GetContent(number)` has all the digits. The note below the table about rounding does not count these cells, or
  those of a column with a `Format`.
- **A provider can have only part of a culture.** A `NumberFormatInfo` has no dates, so dates then use the invariant form,
  such as `2026-12-08`. The culture of the machine is never used.
- **A provider can also change the text of a value,** with a custom formatter. The next section shows one.

### Add a format of your own

.NET lets a provider have an `ICustomFormatter`, which replaces the text of a value. Content uses it too. This one adds
a format `p` for p-values, and keeps the numbers of a culture:

```csharp
using System.Globalization;

internal sealed class PValues(CultureInfo culture) : IFormatProvider, ICustomFormatter
{
    public object? GetFormat(Type? formatType) =>
        formatType == typeof(ICustomFormatter) ? this : culture.GetFormat(formatType);

    public string Format(string? format, object? arg, IFormatProvider? formatProvider) =>
        format is "p" && arg is double p ? (p < 0.001 ? "< 0.001" : p.ToString("F3", culture)) : null!;
}
```

```fsharp
open System.Globalization

type PValues(culture: CultureInfo) =
    interface IFormatProvider with
        member this.GetFormat formatType =
            if formatType = typeof<ICustomFormatter> then box this else culture.GetFormat formatType

    interface ICustomFormatter with
        member _.Format(format, arg, _) =
            match format, arg with
            | "p", (:? float as p) -> if p < 0.001 then "< 0.001" else p.ToString("F3", culture)
            | _ -> Unchecked.defaultof<string>
```

Give it to a writer as the `FormatProvider`:

```csharp
var options = new ContentOptions { FormatProvider = new PValues(CultureInfo.InvariantCulture) };
using var page = new ConsoleContentWriter(Console.Out, options);
page.WriteLine($"Dose: p {0.00002:p}. Age: p {0.0421:p}. Mean: {24.8167:F1}.");
```

```fsharp
do
    let options = ContentOptions(FormatProvider = PValues CultureInfo.InvariantCulture)
    use page = new ConsoleContentWriter(Console.Out, options)
    page.WriteLineFormat $"Dose: p {0.00002:p}. Age: p {0.0421:p}. Mean: {24.8167:F1}."
```

```text
Dose: p < 0.001. Age: p 0.042. Mean: 24.8.
```

- **Return `null` for anything else.** The value then has its usual text. If you return a string for every value, as some
  examples for .NET do, a table no longer rounds its numbers, and dates lose the form `2026-12-08`.
- **A value with a format goes to it first,** before any formatter. So a format such as `{name:upper}` can work for a
  string too. If it returns `null`, steps 1 to 4 go on as above.
- **A value without a format goes to it in step 4,** if no formatter fits it and it does not describe itself. Use a
  formatter to change what one type shows by default, because a formatter can return any content.
- **Some things never go to it.** These are a `null`, a string that you pass to `Write` or `WriteLine`, and a value that
  describes itself, unless it is also an `IFormattable` with a format.
- **The writer escapes what it returns,** as any other string. An invisible direction mark in it shows as `\u200E`.
- **A table does not know whether it rounded a number.** So the note about rounding does not count its cells. Say in the
  heading or in a note of your own what the format leaves out.
- **Give your numbers a culture,** as `p.ToString("F3", culture)` does. Without one, .NET uses the culture of the machine.

## Show a result while you explore

Each call here takes the same value, such as a data frame, a fit or [a type of your own](#describe-your-own-type):

| To | Use |
| --- | --- |
| Print it at a terminal | `page.Write(value)`, where `page` is a [`ConsoleContentWriter`](#print-a-data-frame) |
| Get plain text | `TextContentWriter.Render(value)` |
| Get Markdown | `MarkdownContentWriter.Render(value)` |
| Get HTML for part of a page | `HtmlContentWriter.Render(value)`, as in [the example below](#return-html-to-a-notebook-or-another-host) |
| Save a complete web page | [`HtmlContentWriter.Save`](#save-a-page-to-a-file) with an `HtmlPage` |
| Look at its parts, in a debugger or a test | `ContentOptions.Default.GetContent(value).Blocks` |
| See each value that you enter in F# Interactive | [`fsi.AddPrinter`](#show-content-in-f-interactive) |
| Change how a type looks | [A formatter](#describe-a-type-that-you-do-not-own) in the options of any of these calls. F# Interactive can [also need a printer](#show-a-type-that-you-do-not-own) |

### Return HTML to a notebook or another host

A host is a program that runs your code and shows the result, such as a notebook or a web application. If it takes HTML
as a string, give it the result of `Render`. This function shows at most two rows of a data frame:

```csharp
static string Display(object result) =>
    HtmlContentWriter.Render(result, new ContentOptions { MaxRows = 2 });
```

```fsharp
let display (result: obj) = HtmlContentWriter.Render(result, ContentOptions(MaxRows = 2))
```

For `trial`, it returns this:

```html
<table>
<thead>
<tr><th scope="col" style="text-align:end">Dose</th><th scope="col" style="text-align:end">Response</th></tr>
</thead>
<tbody>
<tr><td style="text-align:end">5</td><td style="text-align:end">9.5</td></tr>
<tr><td colspan="2"><em>(1 row not shown)</em></td></tr>
<tr><td style="text-align:end">20</td><td style="text-align:end">41.25</td></tr>
</tbody>
</table>
<p class="content-table-notes">3 rows and 2 columns.</p>
```

- **This is part of a page,** because the host already has one. It has no stylesheet, so the table looks as the host
  chooses. [Save a page to a file](#save-a-page-to-a-file) lists the classes that a stylesheet can use.
- **Tell the host that the string is HTML.** Otherwise it may escape the string and show the tags. In Blazor, for example,
  use [`MarkupString`](https://learn.microsoft.com/aspnet/core/blazor/components/#raw-html).
- **A host that also takes plain text or Markdown** can have both. Call `Render` on `TextContentWriter` or
  `MarkdownContentWriter` with the same value and options.
- **You need no other package.** A host has its own way to register a function such as this one.
- **A `RawBlock` is not escaped.** Read [how to write values that somebody else gave
  you](#write-values-that-somebody-else-gave-you) before you show one.

## Show content in F# Interactive

F# Interactive runs F# code as you type it, and prints each value. By default it shows a data frame as
`seq [seq [5; 10; 20]; seq [9.5; 23.7; 41.25]]`, or as only the name of its type. The last line here makes it print the
table. Start `dotnet fsi`, then enter this:

```fsharp
#i "nuget: https://f.feedz.io/axiotypic/axiotypic-dotnet/nuget/index.json"
#r "nuget: Axiotypic.DataFrames"

open Axiotypic.Content
open Axiotypic.DataFrames

fsi.AddPrinter(fun (value: IContentSource) -> "\n" + TextContentWriter.Render value);;
```

The function applies to every value that has content. Other values, such as a list of numbers, look as they always do:

```fsharp
let trial =
    DataFrame.Create(
        Series.Create([| 5; 10; 20 |], name = "Dose"),
        Series.Create([| 9.5; 23.7; 41.25 |], name = "Response")
    );;

[ 1; 2; 3 ];;
```

```text
val trial: DataFrame =

Dose  Response
----  --------
   5       9.5
  10      23.7
  20     41.25

3 rows and 2 columns.


val it: int list = [1; 2; 3]
```

- **Keep the `"\n"`.** F# Interactive puts spaces before the first line only, so without it the headings of the table do
  not line up with the columns.
- **A `RichContent` is not an `IContentSource`,** so the function does not apply to it. For one called `content`, enter
  `content.Blocks[0];;` to see the properties of its first block, such as `Rows` and `Columns`. Enter
  `printf "%s" (content.ToString());;` to print only its text.
- **To run this for each session,** save the first block as a file, such as `content.fsx`, and start
  `dotnet fsi --use:content.fsx`.
- **A script that you run with `dotnet fsi script.fsx`** prints no values by itself. Use a writer there.

### Show a type that you do not own

The function above applies only to an `IContentSource`. So for a type from .NET or from another package, a formatter in
its options changes nothing here. Add a printer for that type as well:

```fsharp
open System

let formatters =
    ContentFormatters.Empty.With<TimeSpan>(fun time inner ->
        RichContent.Create(ParagraphBlock(inner.Format $"{time.TotalMinutes:F1} min")))

let options = ContentOptions(Formatters = formatters)

fsi.AddPrinter(fun (value: TimeSpan) -> TextContentWriter.Render(value, options));;

TimeSpan.FromSeconds 750L;;
```

```text
val it: TimeSpan = 12.5 min
```

## Choose the culture and the limits

Every writer takes a `ContentOptions` after its output. `Render` takes one after the value.

| Property | Default | What it does |
| --- | --- | --- |
| `FormatProvider` | The invariant culture | Chooses the form of numbers and dates, also [with a format or a formatter](#combine-a-format-a-formatter-and-a-culture). The culture of the machine never matters |
| `MaxRows` | 20 | The most rows to show of a data frame. It does not limit a table that you make yourself |
| `MaxColumns` | 100 | The most columns to show of a data frame, or of another table that has `CanDropColumns` |
| `MaxDigits` | 6 | The target number of significant digits [in a table](#make-a-table-from-your-own-rows) |
| `Formatters` | None | [Describes types that you do not own](#describe-a-type-that-you-do-not-own) |

Set a limit to `null` to remove it.

**Give the writer the number, and not text from `ToString`.** `ToString` uses the culture of the machine, so your report
could differ on another computer. Some cultures also put an invisible direction mark in a number or a date, such as
before the minus sign in Hebrew. The mark stays there if the writer formats the number. In text from `ToString` it shows
as `\u200E`, because the writer cannot tell who put it there. `options.Text($"{value:F2}")` keeps it too.

## Choose when a value becomes text

You can keep a result in three forms. Each form fixes more than the one before it:

| What you keep | What you can still change | Use it when |
| --- | --- | --- |
| The value, such as a data frame | Everything | You may want another culture, more rows or more digits later |
| Its `RichContent`, from `options.GetContent(value)` | The format, such as Markdown or HTML, and the layout | Several documents must show the same numbers |
| A string, from `Render` or `ToString` | Nothing | You need one format in one place, such as a log |

**The numbers in a `RichContent` are already text.** A writer with other options does not format them again. Here the
content has German numbers and at most two rows. The writer has American numbers and the usual limit of 20 rows:

```csharp
using System.Globalization;

var german = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE"), MaxRows = 2 };
var american = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("en-US") };
var content = german.GetContent(trial);

using var page = new TextContentWriter(Console.Out, american);
page.WriteLine("From the content:");
page.Write(content);
page.WriteLine("From the data frame:");
page.Write(trial);
```

```fsharp
open System.Globalization

let german = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo "de-DE", MaxRows = 2)
let american = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo "en-US")
let content = german.GetContent trial

do
    use page = new TextContentWriter(Console.Out, american)
    page.WriteLine "From the content:"
    page.Write content
    page.WriteLine "From the data frame:"
    page.Write trial
```

```text
From the content:

Dose  Response
----  --------
   5       9,5
(1 row not shown)
  20     41,25

3 rows and 2 columns.

From the data frame:

Dose  Response
----  --------
   5       9.5
  10      23.7
  20     41.25

3 rows and 2 columns.
```

So to change the culture or the rows, write the original value again. The options act at two different times:

| When | What is decided |
| --- | --- |
| A value gives its content | The culture of its numbers and dates, `MaxDigits`, `MaxRows` and the formatters |
| A writer writes the content | The markup, the escaping, the styles, the width of the columns and `MaxColumns`. Also the culture of the counts that the writer adds, such as `(2,980 rows not shown)` |

- **Give the writer the `FormatProvider` that made the content.** Otherwise one table can mix two cultures. The
  `3.000 rows` of a German data frame are in the content, but an American writer adds `(2,980 rows not shown)`.
- **Do not give the writer the same formatter for `object` or `RichContent`.** The writer asks its formatters about the
  `RichContent` itself, so one that adds a note adds it twice. Any other formatter can stay. It does not see the values
  in the content, but it still applies to other values that you give to the writer. To remove all the formatters, write
  `options with { Formatters = ContentFormatters.Empty }` in C#. In F#, make a new `ContentOptions` with the same
  `FormatProvider` and `MaxColumns`.
- **`MaxColumns` waits for the writer.** The content holds every column, so a writer with a larger limit shows more of
  them. The limit is only for a table with `CanDropColumns`, such as that of a data frame.
- **`ToString` on a `RichContent` or a `Block`** gives what a `TextContentWriter` with the default options writes. Its
  documentation says "invariant culture", but that is only for the counts that the writer adds. German numbers in the
  content stay German. The limit is 100 columns, whatever the limit in the options that made the content.
- **An image is not captured.** An `ImageBlock` holds the function that makes the image, and a writer that needs the image
  calls it each time. If its data changes, so does the image. The title and the description stay as they were.
- **A `ContentReport` keeps content, not values.** The [live writer](#show-a-report-while-the-program-runs) decides the
  culture, the digits, the rows and the formatters for each value in it. The writer of a document adds its counts in its
  own culture, so give it the `FormatProvider` of the live writer. Its formatters do not see the values, but one for
  `object` runs on the whole report. If that one adds a note, the document has another note at its end.

### Keep the styles and links of text

`RichText.ToString` gives only the characters. Pass the `RichText` itself to a writer to keep its styles and links:

```csharp
using var page = new MarkdownContentWriter(Console.Out);
var protocol = RichText.Link("the protocol", new Uri("https://example.org/protocol"));
RichText advice = $"Read {RichText.Strong("all")} of {protocol}.";
page.WriteLine(advice);
page.WriteLine(advice.ToString());
```

```fsharp
do
    use page = new MarkdownContentWriter(Console.Out)
    let all = RichText.Strong "all"
    let protocol = RichText.Link("the protocol", Uri "https://example.org/protocol")
    let advice = page.Options.Format $"Read {all} of {protocol}."
    page.WriteLine advice
    page.WriteLine(advice.ToString())
```

```markdown
Read **all** of [the protocol](https://example.org/protocol).\
Read all of the protocol.
```

## Write values that somebody else gave you

Pass names and comments as text so the writer can escape characters that act on a terminal or a web page.

- **Text shows as it is.** It cannot add markup in Markdown or HTML. A control character, or one that changes the
  direction of text, shows as an escape such as `\u001B`.
- **An equation** is TeX, so text in it needs [`Equation.Text`](#write-an-equation) first.
- **A link** must be an `http`, `https` or `mailto` address. Any other fails where you make it.
- **Use trusted images.** The HTML writer embeds an image in an `img` element. The Markdown writer saves the original
  bytes. Someone can open an SVG file on its own, where scripts can run.
- **Quarto** replaces a shortcode such as `{{< env HOME >}}` even inside code, so the Markdown writer uses HTML for code
  that holds one. If Quarto makes a PDF or a Word file, a code block like that is missing from it.

**A `RawBlock` is the exception.** It holds markup for one format, and other content for the rest. **No writer escapes the
markup,** so escape each value in it for its format first. This example escapes a name for HTML:

```csharp
using System.Net;

var name = "Smith & Sons";
var markup = $"<p><mark>{WebUtility.HtmlEncode(name)}</mark></p>";

using var page = new HtmlContentWriter(Console.Out);
page.WriteBlock(new RawBlock("text/html", markup, RichContent.Create(new ParagraphBlock(name))));
```

```fsharp
open System.Net

let name = "Smith & Sons"
let markup = $"<p><mark>{WebUtility.HtmlEncode name}</mark></p>"

do
    use page = new HtmlContentWriter(Console.Out)
    page.WriteBlock(RawBlock("text/html", markup, RichContent.Create(ParagraphBlock name)))
```

```html
<p><mark>Smith &amp; Sons</mark></p>
```
