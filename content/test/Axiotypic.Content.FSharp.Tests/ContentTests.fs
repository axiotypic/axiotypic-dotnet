// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Content.FSharp.Tests.ContentTests

open System
open System.Collections.Immutable
open System.Globalization
open System.IO
open Axiotypic.Content
open Xunit

/// The example in the design. It must compile as it is there.
type DoseSummary(drug: string, mean: float, lower: float, upper: float) =
    interface IContentSource with
        member _.ToContent options =
            RichContent.Create(
                HeadingBlock(1, drug),
                ParagraphBlock(options.Format($"Mean {mean:F2}, 90%% interval {lower:F2} to {upper:F2}."))
            )

type Dose = { Drug: string; Mean: float }

let private lines (text: string) = text.Split '\n'

let private write (action: ContentWriter -> unit) =
    use output = new StringWriter(NewLine = "\n")

    do
        use page = new TextContentWriter(output)
        action page

    lines (output.ToString())

/// Runs a test as a machine set to German would.
let private inGerman action =
    let previous = CultureInfo.CurrentCulture
    CultureInfo.CurrentCulture <- CultureInfo.GetCultureInfo "de-DE"

    try
        action ()
    finally
        CultureInfo.CurrentCulture <- previous

[<Fact>]
let ``The examples in the design give the same text in F# as in C#, on a machine set to German`` () =
    inGerman (fun () ->
        let mean, rows = 12.345, 1200

        let written =
            write (fun page ->
                page.WriteHeading(1, "Dose study")
                page.WriteFormat($"The mean response is {mean:F2} in {rows} rows.")
                page.Write(DoseSummary("Aspirin", 12.345, 10.0, 14.5)))

        Assert.Equal<string>(
            [|
                "Dose study"
                "=========="
                ""
                "The mean response is 12.35 in 1200 rows."
                ""
                "Aspirin"
                "-------"
                ""
                "Mean 12.35, 90% interval 10.00 to 14.50."
                ""
            |],
            written
        ))

[<Fact>]
let ``Each kind of value can be written without a cast`` () =
    let code = RichText.Code "x"

    let written =
        write (fun page ->
            page.WriteLine "text"
            page.WriteLine 1.5
            page.WriteLine(RichText.Strong "strong")
            page.WriteLineFormat $"{code} is {DateOnly(2026, 12, 8)}"
            page.WriteLine()
            page.WriteBlock(ListBlock(ListKind.Numbered, "one", RichText.Emphasis "two")))

    Assert.Equal<string>([| "text"; "1.5"; "strong"; "x is 2026-12-08"; ""; "1. one"; "2. two"; "" |], written)

[<Fact>]
let ``A table takes functions, and a copy adds a title and notes`` () =
    let options = ContentOptions.Default

    let table =
        TableBlock.Create(
            options,
            [ struct ("a", 0.1 + 0.2); struct ("b", 1234567.8) ],
            ContentColumn("Name", (fun (struct (name, _)) -> box name)),
            ContentColumn("Value", (fun (struct (_, value)) -> box value))
        )

    let titled = TableBlock(table, Title = "Values", Notes = [| RichText.op_Implicit "Two rows." |].ToImmutableArray())

    Assert.Equal<string>(
        [|
            "Values"
            ""
            "Name    Value"
            "----  -------"
            "a         0.3"
            "b     1234568"
            ""
            "Two rows."
            "Some numbers are rounded to 6 significant digits or to a whole number."
            ""
        |],
        lines (TextContentWriter.Render titled)
    )

[<Fact>]
let ``A formatter can add to the usual content of its value`` () =
    let formatters =
        ContentFormatters.Empty.With<DoseSummary>(fun summary options ->
            RichContent.Create(HeadingBlock(1, "Study")).Add(options.GetContent(summary).Nest()))

    let text = TextContentWriter.Render(DoseSummary("Aspirin", 1, 0, 2), ContentOptions(Formatters = formatters))

    Assert.Equal<string>(
        [| "Study"; "====="; ""; "Aspirin"; "-------"; ""; "Mean 1.00, 90% interval 0.00 to 2.00."; "" |],
        lines text
    )

[<Fact>]
let ``The output stays open unless the caller hands it over`` () =
    let openStream = new MemoryStream()

    do
        use page = new TextContentWriter(new StreamWriter(openStream))
        page.WriteLine "kept"

    Assert.True openStream.CanWrite
    Assert.True(openStream.Length > 0L)

    let closedStream = new MemoryStream()

    do
        use page = new TextContentWriter(new StreamWriter(closedStream), CloseOutput = true)
        page.WriteLine "closed"

    Assert.False closedStream.CanWrite

[<Fact>]
let ``The table in the README compiles as it is there`` () =
    let options = ContentOptions.Default
    let doses = [ { Drug = "Aspirin"; Mean = 12.5 } ]

    let table = TableBlock.Create(options, doses, ContentColumn("Drug", _.Drug), ContentColumn("Mean", _.Mean))

    let written = write (fun page -> page.Write(TableBlock(table, Title = "Doses")))
    Assert.Equal<string>([| "Doses"; ""; "Drug     Mean"; "-------  ----"; "Aspirin  12.5"; "" |], written)

    let short = write (fun page -> page.WriteTable(doses, ContentColumn("Drug", _.Drug), ContentColumn("Mean", _.Mean)))

    Assert.Equal<string>([| "Drug     Mean"; "-------  ----"; "Aspirin  12.5"; "" |], short)

[<Fact>]
let ``The settings of a terminal give styles and a width`` () =
    use output = new StringWriter(NewLine = "\n")
    let mean = RichText.Strong "mean"

    do
        use page = new ConsoleContentWriter(output, Terminal = TerminalSettings(Width = 12, UsesEscapes = true))
        page.WriteHeading(2, "Dose study")
        page.WriteLineFormat($"The {mean} is {12.345:F2}.")

    Assert.Equal<string>(
        [| "\027[1mDose study\027[22m"; ""; "The \027[1mmean\027[22m is"; "12.35."; "" |],
        lines (output.ToString())
    )
    Assert.Equal(Nullable(), (TerminalSettings.For output).Width)

[<Fact>]
let ``The example of a directory for figures in the README compiles as it is there`` () =
    let directory = Directory.CreateTempSubdirectory "axiotypic-content-"
    let figures = Path.Combine(directory.FullName, "figures")
    use output = new StringWriter(NewLine = "\n")
    let figure = ImageBlock("Points rise.", ImageSource.Svg(fun output -> output.Write "<svg/>"B), Title = "Dose")

    try
        do
            use page = new ConsoleContentWriter(output, Files = SavedFiles.Always, FileDirectory = figures)
            page.Write figure

        let path = Path.Combine(figures, "dose.html")
        Assert.Equal<string>([| "Dose"; "Points rise."; path; "" |], lines (output.ToString()))
        Assert.Contains("<h1>Dose</h1>", File.ReadAllText path)
    finally
        directory.Delete true

[<Fact>]
let ``The examples of Markdown and HTML in the README compile as they are there`` () =
    let directory = Directory.CreateTempSubdirectory "axiotypic-content-"
    let path name = Path.Combine(directory.FullName, name)

    let figure = ImageBlock("Points rise.", ImageSource.Svg(fun output -> output.Write "<svg/>"B), Title = "Dose")

    try
        do
            use page =
                new MarkdownContentWriter(
                    new StreamWriter(path "report.md", NewLine = "\n"),
                    CloseOutput = true,
                    Images = ImageFolder(path "images", "images")
                )

            page.WriteHeading(1, "Dose study")
            page.Write figure

        do
            use page =
                new HtmlContentWriter(
                    new StreamWriter(path "report.html", NewLine = "\n"),
                    CloseOutput = true,
                    Page = HtmlPage("Dosis", Language = "de")
                )

            page.WriteHeading(1, "Dose study")
            page.Write figure

        Assert.Equal(
            "# Dose study\n\n**Dose**\n\n![Points rise.](images/dose.svg)\n",
            File.ReadAllText(path "report.md")
        )

        Assert.Equal("<svg/>", File.ReadAllText(path "images/dose.svg"))
        Assert.Contains("<html lang=\"de\">", File.ReadAllText(path "report.html"))
        Assert.Contains("<h1>Dose study</h1>\n<figure><img alt=\"Points rise.\"", File.ReadAllText(path "report.html"))
    finally
        directory.Delete true

[<Fact>]
let ``Render gives the Markdown or the HTML of one value`` () =
    Assert.Equal("**a**\n", MarkdownContentWriter.Render(RichText.Strong "a"))
    Assert.Equal("<p><strong>a</strong></p>\n", HtmlContentWriter.Render(RichText.Strong "a"))

[<Fact>]
let ``A negative number in Hebrew keeps its invisible mark, and text from somebody else does not`` () =
    let options = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo "he-IL")
    let name = "\u200Ea"
    Assert.Equal("\\u200Ea \u200E-1.5\n", TextContentWriter.Render(options.Format($"{name} {-1.5:F1}"), options))
