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

let private lines (text: string) = text.Split '\n'

let private write (action: ContentWriter -> unit) =
    use output = new StringWriter(NewLine = "\n")

    do
        use page = new TextContentWriter(output)
        action page

    lines (output.ToString())

/// Runs a test as a machine set to another culture would.
let private inCulture (name: string) action =
    let previous = CultureInfo.CurrentCulture
    CultureInfo.CurrentCulture <- CultureInfo.GetCultureInfo name

    try
        action ()
    finally
        CultureInfo.CurrentCulture <- previous

let private inGerman action = inCulture "de-DE" action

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
let ``Characters, arrays and spans are text, as a string is`` () =
    let letters = [| 'a'; '\r'; '\n'; 'b' |]
    let missing: string | null = null

    let written =
        write (fun page ->
            for letter in letters do
                page.Write letter

            page.Write letters
            page.Write(letters.AsSpan(1, 2))
            page.Write("(c)".AsSpan(1, 1))
            page.Write(ArraySegment<char>(letters, 3, 1))
            page.Write missing
            page.Write $"{1.5}"
            page.WriteLine 'd'
            page.WriteLine letters
            page.WriteLine(letters.AsSpan(3)))

    Assert.Equal<string>([| "a"; "ba"; "b"; "cb1.5d"; "a"; "b"; "b"; "" |], written)

[<Fact>]
let ``A line feed in an interpolated string ends the line only if F# makes the string first`` () =
    let feed = '\n'
    Assert.Equal<string>([| "a"; "b"; "" |], write (fun page -> page.Write $"a{feed}b"))
    Assert.Equal<string>([| "a\\nb"; "" |], write (fun page -> page.WriteFormat $"a{feed}b"))

[<Fact>]
let ``A method that takes an array can be the writer`` () =
    let written =
        write (fun page ->
            let write = Action<char[]> page.Write
            write.Invoke [| 'a' |]
            [| [| 'b' |]; [| 'c' |] |] |> Array.iter page.WriteLine)

    Assert.Equal<string>([| "ab"; "c"; "" |], written)

[<Fact>]
let ``A formatter gets a character or an array only if the caller boxes it`` () =
    let text (content: string) = RichContent.Create(ParagraphBlock content)

    let formatters = ContentFormatters.Empty.With<char>(fun _ _ -> text "one").With<char[]>(fun _ _ -> text "many")

    use output = new StringWriter(NewLine = "\n")

    do
        use page = new TextContentWriter(output, ContentOptions(Formatters = formatters))
        page.Write 'a'
        page.WriteLine [| 'b'; 'c' |]
        page.Write(box 'a')
        page.Write(box [| 'b'; 'c' |])

    Assert.Equal("abc\n\none\n\nmany\n", output.ToString())

/// The default version of F# needs no box here. The preview version, which this repository uses, gives the value the type of
/// another overload without it.
let private writeAny (page: ContentWriter) (value: 'T) = page.Write(box value)

let private writeAnyValue (page: ContentWriter) (value: 'T) = page.WriteValue value

[<Theory>]
[<InlineData("none", "a x\n", "a x\n")>]
[<InlineData("one", "a \n\nformatted\n", "a formatted\n")>]
[<InlineData("several", "a \n\nh\n=\n\np\n", null)>]
let ``WriteValue sends a string and a RichText to a formatter, and Write does not``
    kind
    expected
    (inLine: string | null)
    =
    let content =
        match kind with
        | "one" -> RichContent.Create(ParagraphBlock "formatted")
        | _ -> RichContent.Create(HeadingBlock(1, "h"), ParagraphBlock "p")

    let formatters =
        if kind = "none" then
            ContentFormatters.Empty
        else
            ContentFormatters.Empty.With<string>(fun _ _ -> content).With<RichText>(fun _ _ -> content)

    let options = ContentOptions(Formatters = formatters)
    let text, rich = "x", options.Text "x"

    let afterA (action: ContentWriter -> unit) =
        use output = new StringWriter(NewLine = "\n")

        do
            use page = new TextContentWriter(output, options)
            page.Write "a "
            action page

        output.ToString()

    for action in
        [
            (fun (page: ContentWriter) -> page.Write text)
            (fun page -> page.Write rich)
            (fun page -> page.WriteLine text)
            (fun page -> page.WriteLine rich)
        ] do
        Assert.Equal("a x\n", afterA action)

    for action in
        [
            (fun (page: ContentWriter) -> page.WriteValue text)
            (fun page -> page.WriteValue rich)
            (fun page -> page.Write(box text))
            (fun page -> page.Write(box rich))
            (fun page -> writeAny page text)
            (fun page -> writeAny page rich)
            (fun page -> writeAnyValue page text)
            (fun page -> writeAnyValue page rich)
        ] do
        Assert.Equal(expected, afterA action)

    for action in
        [ (fun (page: ContentWriter) -> page.WriteFormat $"{text}"); (fun page -> page.WriteFormat $"{rich}") ] do
        match inLine with
        | null -> Assert.Throws<ArgumentException>(fun () -> afterA action |> ignore) |> ignore
        | line -> Assert.Equal(line, afterA action)

    let alone = expected.Substring(2).TrimStart '\n'
    Assert.Equal(alone, TextContentWriter.Render(text, options))
    Assert.Equal(alone, TextContentWriter.Render(rich, options))

    let missing: string | null = null
    Assert.Equal("a \n", afterA (fun page -> page.WriteValue missing))
    Assert.Equal("a \n", afterA (fun page -> page.WriteValue null))
    Assert.Equal("", TextContentWriter.Render(missing, options))

[<Fact>]
let ``An equation with a number and a name is the same in F# as in C#, on a machine set to German`` () =
    inGerman (fun () ->
        let slope, name = -0.25, Equation.Text "hours_slept"
        let model = RichText.Equation $$"""y = {{slope:F2}} x_{{{name}}} + \varepsilon"""

        let written =
            write (fun page ->
                page.WriteBlock(EquationBlock $$"""y = {{slope}} x""")
                page.WriteLineFormat $"The model is {model}.")

        Assert.Equal<string>([| "y = -0.25 x"; ""; "The model is y = -0.25 x[hours_slept] + epsilon."; "" |], written)

        Assert.Equal(
            "$y = -0.25 x_{\\text{hours}\\underline{\\phantom{n}}\\text{slept}} + \\varepsilon$\n",
            MarkdownContentWriter.Render model
        ))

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
let ``A table speaks of rounding only for a column that it shows`` () =
    let render (most: int) rounded =
        let options = ContentOptions(MaxColumns = Nullable most)

        let columns =
            [|
                for column in 0..2 ->
                    ContentColumn<int>($"c{column}", (fun row -> if column = rounded then box 1.23456789 else box row))
            |]

        let table = TableBlock(TableBlock.Create(options, [ 1 ], columns), CanDropColumns = true)
        Assert.Equal(Nullable 6, table.RoundedDigits)
        TextContentWriter.Render(table, options)

    let note = "Some numbers are rounded"
    Assert.DoesNotContain(note, render 2 1)
    Assert.Contains("1 of 3 columns is not shown.", render 2 1)
    Assert.Contains(note, render 2 0)
    Assert.Contains(note, render 3 1)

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

/// Gives a custom formatter, and no numbers or dates. It can replace each value, as in an interpolated string of .NET.
type private CustomProvider() =
    interface IFormatProvider with
        member this.GetFormat formatType = if formatType = typeof<ICustomFormatter> then box this else null

    interface ICustomFormatter with
        member _.Format(format, _, _) = $"custom {format}".TrimEnd()

[<Fact>]
let ``A format comes before a formatter, and the provider gives the text of a number`` () =
    let number = 1234.56789

    let formatters =
        ContentFormatters.Empty.With<float>(fun number inner ->
            RichContent.Create(ParagraphBlock(inner.Format $"<{number:F1}>")))

    let check provider formatters (alone: string) (formatted: string) =
        let options = ContentOptions(FormatProvider = provider, Formatters = formatters)
        use output = new StringWriter(NewLine = "\n")

        do
            use page = new TextContentWriter(output, options)
            page.WriteLineFormat $"{number} {number:F2}"

        Assert.Equal($"{alone} {formatted}\n", output.ToString())
        Assert.Equal($"{alone} {formatted}", options.Format($"{number} {number:F2}").ToString())
        Assert.Equal($"{alone}\n", TextContentWriter.Render(number, options))

        let cell (format: string | null) =
            let column = ContentColumn<float>("a", (fun value -> box value), Format = format)
            let table = TableBlock.Create(options, [ number ], column)
            string (table.Rows[0][0])

        Assert.Equal(formatted, cell "F2")
        cell null

    let numbers = CultureInfo.GetCultureInfo("de-DE").NumberFormat

    Assert.Equal("custom", check (CustomProvider()) ContentFormatters.Empty "custom" "custom F2")
    Assert.Equal("1234,57", check numbers ContentFormatters.Empty "1234,56789" "1234,57")
    Assert.Equal("<custom F1>", check (CustomProvider()) formatters "<custom F1>" "custom F2")
    Assert.Equal("<1234,6>", check numbers formatters "<1234,6>" "1234,57")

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
let ``A reader sees a paragraph when the program ends it and flushes the output`` () =
    use stream = new MemoryStream()
    use output = new StreamWriter(stream, NewLine = "\n")
    let shown () = Text.Encoding.UTF8.GetString(stream.ToArray())
    let page = new MarkdownContentWriter(output)
    page.EndParagraph()
    page.WriteLine "First"
    page.Write "Second"
    output.Flush()
    Assert.Equal("", shown ())

    page.EndParagraph()
    page.EndParagraph()
    output.Flush()
    Assert.Equal("First\\\nSecond\n", shown ())

    page.Write "Third"
    output.Flush()
    Assert.Equal("First\\\nSecond\n", shown ())
    page.Dispose()
    Assert.Equal("First\\\nSecond\n\nThird\n", shown ())
    Assert.Throws<ObjectDisposedException>(fun () -> page.EndParagraph()) |> ignore

[<Fact>]
let ``A section of a live report shows a paragraph once when the program ends it`` () =
    use stream = new MemoryStream()
    use output = new StreamWriter(stream, NewLine = "\n")
    let shown () = Text.Encoding.UTF8.GetString(stream.ToArray())
    use live = new HtmlContentWriter(output)
    let report = ContentReport("Study", live)
    let section = report.AddSection "A"
    section.Write "a1"
    section.EndParagraph()
    output.Flush()
    let first = "<h1>Study</h1>\n<h2>A</h2>\n<p>a1</p>\n"
    Assert.Equal(first, shown ())

    section.EndParagraph()
    section.Write "a2"
    section.EndParagraph()
    output.Flush()
    Assert.Equal(first + "<p>a2</p>\n", shown ())
    Assert.Equal(shown (), HtmlContentWriter.Render report)

    section.Dispose()
    Assert.Throws<ObjectDisposedException>(fun () -> section.EndParagraph()) |> ignore

/// A writer from outside the library. It says when it releases what it owns.
type private OwningWriter(steps: ResizeArray<string>, fails: string) =
    inherit ContentWriter(TextWriter.Null, null)

    let step name =
        steps.Add name

        if name = fails then raise (IOException name)

    override _.WriteCore _ = step "block"
    override _.WriteEnd() = step "end"

    override _.Dispose(disposing: bool) =
        if disposing then step "release"

        base.Dispose disposing

[<Theory>]
[<InlineData("", "block end release")>]
[<InlineData("block", "block release")>]
[<InlineData("end", "block end release")>]
let ``A writer releases what it owns once, also if the end of the document fails`` (fails: string) (expected: string) =
    let steps = ResizeArray()
    let writer = new OwningWriter(steps, fails)
    writer.WriteLine "pending"

    if fails = "" then
        writer.Dispose()
    else
        Assert.Equal(fails, Assert.Throws<IOException>(fun () -> writer.Dispose()).Message)

    writer.Dispose()
    Assert.Equal(expected, String.Join(' ', steps))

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
let ``Markdown and a page in another language can be saved to files`` () =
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
let ``A saved file takes the place of the old one only if the whole document succeeds`` () =
    let directory = Directory.CreateTempSubdirectory "axiotypic-content-"
    let path name = Path.Combine(directory.FullName, name)
    let german = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo "de-DE")

    try
        TextContentWriter.Save(path "report.txt", (fun page -> page.WriteLineFormat $"{1.5}"), german)
        MarkdownContentWriter.Save(path "report.md", (fun page -> page.WriteHeading(1, "Dose study")))
        HtmlContentWriter.Save(path "part.html", null, (fun page -> page.WriteLineFormat $"{1.5}"), german)
        HtmlContentWriter.Save(
            path "report.html",
            HtmlPage "Dose study",
            (fun page -> page.WriteHeading(1, "Dose study"))
        )

        Assert.Throws<InvalidOperationException>(fun () ->
            HtmlContentWriter.Save(
                path "report.html",
                HtmlPage "Dose study",
                fun page ->
                    page.WriteLine "half"
                    invalidOp "The data is missing."
            ))
        |> ignore

        Assert.Equal("1,5\n", File.ReadAllText(path "report.txt"))
        Assert.Equal("# Dose study\n", File.ReadAllText(path "report.md"))
        Assert.Equal("<p>1,5</p>\n", File.ReadAllText(path "part.html"))
        Assert.EndsWith("<body>\n<h1>Dose study</h1>\n</body>\n</html>\n", File.ReadAllText(path "report.html"))
        Assert.Equal(4, directory.GetFiles().Length)
    finally
        directory.Delete true

[<Fact>]
let ``Equal texts and headings are equal in F#, and a style can go on a string or on text`` () =
    let german = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo "de-DE")
    let mean = RichText.Strong(german.Format $"{24.8167:F1}")

    Assert.True((mean = RichText.Strong "24,8"))
    Assert.True((mean <> RichText.Emphasis "24,8"))
    Assert.True((TableHeading("Dose", CellAlignment.End) = TableHeading("Dose", CellAlignment.End)))
    Assert.Equal<RichText list>([ mean ], [ "24,8" ] |> List.map RichText.Strong)
    Assert.Equal<RichText list>([ mean ], [ german.Format $"{24.8167:F1}" ] |> List.map RichText.Strong)

let private markdown (options: ContentOptions) (action: MarkdownContentWriter -> unit) =
    use output = new StringWriter(NewLine = "\n")

    do
        use page = new MarkdownContentWriter(output, options)
        action page

    output.ToString()

[<Theory>]
[<InlineData("de-DE", "en-US", ".")>]
[<InlineData("en-US", "de-DE", ",")>]
let ``Each call with Format in its name keeps styles, links, digits and escaping``
    (machine: string)
    (writer: string)
    (separator: string)
    =
    inCulture machine (fun () ->
        let options = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo writer)
        let total, name = RichText.Strong "Total", "<b> & *x*"
        let link = RichText.Link("protocol", Uri "https://example.com/a")
        let number, known = 1234.5678, true

        let shown =
            @"**Total** of \<b> & \*x\* in the [protocol](https://example.com/a): "
            + $"1234{separator}57 and 0{separator}30000000000000004\n"

        let html =
            "<strong>Total</strong> of &lt;b&gt; &amp; *x* in the <a href=\"https://example.com/a\">protocol</a>: "
            + $"1234{separator}57 and 0{separator}30000000000000004"

        let text = options.Format $"{total} of {name} in the {link}: {number:F2} and {0.1 + 0.2}"

        for write in
            [
                (fun (page: MarkdownContentWriter) ->
                    page.WriteFormat $"{total} of {name} in the {link}: {number:F2} and {0.1 + 0.2}")
                (fun page -> page.WriteLineFormat $"{total} of {name} in the {link}: {number:F2} and {0.1 + 0.2}")
                // Each branch of an F# condition keeps its values, unlike one in C#.
                (fun page ->
                    page.WriteLineFormat(
                        if known then $"{total} of {name} in the {link}: {number:F2} and {0.1 + 0.2}" else $"none"
                    ))
            ] do
            Assert.Equal(shown, markdown options write)

        Assert.Equal(
            "# " + shown,
            markdown options (fun page ->
                page.WriteHeadingFormat(1, $"{total} of {name} in the {link}: {number:F2} and {0.1 + 0.2}"))
        )

        Assert.Equal(shown, MarkdownContentWriter.Render(text, options))
        Assert.Equal($"<p>{html}</p>\n", HtmlContentWriter.Render(text, options)))

[<Theory>]
[<InlineData("de-DE", "en-US", ".")>]
[<InlineData("en-US", "de-DE", ",")>]
let ``A FormattableString that is a value keeps styles, links and the culture of the options``
    (machine: string)
    (writer: string)
    (separator: string)
    =
    inCulture machine (fun () ->
        let options = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo writer)
        let total = RichText.Strong "Total"
        let link = RichText.Link("protocol", Uri "https://example.com/a")
        let text: FormattableString = $"{total} in the {link}: {1234.5678:F2}"
        let lines: FormattableString = $"{total} in\nthe {link}: {1234.5678:F2}"
        let shown = $"**Total** in the [protocol](https://example.com/a): 1234{separator}57\n"

        let shownLines =
            "<p><strong>Total</strong> in<br>\nthe <a href=\"https://example.com/a\">protocol</a>: "
            + $"1234{separator}57</p>\n"

        for write in
            [
                (fun (page: MarkdownContentWriter) -> page.Write text)
                (fun page -> page.WriteLine text)
                (fun page -> page.WriteFormat $"{text}")
                (fun page -> page.Write(options.GetContent text))
            ] do
            Assert.Equal(shown, markdown options write)

        Assert.Equal(shown, MarkdownContentWriter.Render(text, options))
        Assert.Equal(shownLines, HtmlContentWriter.Render(lines, options))
        Assert.Equal(shownLines, HtmlContentWriter.Render(options.GetContent lines, options)))

[<Fact>]
let ``A formatter for a FormattableString comes before its own text`` () =
    let formatters =
        ContentFormatters.Empty.With<FormattableString>(fun _ _ -> RichContent.Create(ParagraphBlock "replacement"))

    let options = ContentOptions(Formatters = formatters)
    let strong = RichText.Strong "dose"
    let text: FormattableString = $"The {strong}"
    Assert.Equal("replacement\n", MarkdownContentWriter.Render(text, options))
    Assert.Equal("replacement\n", markdown options (fun page -> page.Write text))
    Assert.Equal("The **dose**\n", markdown options (fun page -> page.WriteFormat text))

[<Fact>]
let ``Calls without Format in their name still compile, and F# makes their text first`` () =
    inGerman (fun () ->
        let options = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo "de-DE")
        let strong = RichText.Strong "dose"
        let made = $"The {strong} is {1.5:F1}"

        for write in
            [
                (fun (page: MarkdownContentWriter) -> page.WriteHeading(1, $"The {strong} is {1.5:F1}"))
                (fun page -> page.WriteHeading(1, made))
                (fun page -> page.WriteHeading(1, $"The {strong} is " + $"{1.5:F1}"))
                (fun page ->
                    page.WriteHeading(1, (if strong.Runs.IsEmpty then "none" else $"The {strong} is {1.5:F1}")))
            ] do
            Assert.Equal("# The dose is 1.5\n", markdown options write)

        Assert.Equal("The dose is 1.5\n", markdown options (fun page -> page.WriteLine $"The {strong} is {1.5:F1}"))
        Assert.Equal("The dose is 1.5\n", MarkdownContentWriter.Render($"The {strong} is {1.5:F1}", options))

        for write in
            [
                (fun (page: MarkdownContentWriter) ->
                    page.WriteHeading(1, page.Options.Format $"The {strong} is {1.5:F1}"))
                (fun page -> page.WriteHeadingFormat(1, $"The {strong} is {1.5:F1}"))
            ] do
            Assert.Equal("# The **dose** is 1,5\n", markdown options write)

        Assert.Equal("# **dose**\n", markdown options (fun page -> page.WriteHeading(1, strong)))
        Assert.Equal("# dose\n", markdown options (fun page -> page.WriteHeading(1, "dose"))))

[<Fact>]
let ``Render gives the Markdown or the HTML of one value`` () =
    Assert.Equal("**a**\n", MarkdownContentWriter.Render(RichText.Strong "a"))
    Assert.Equal("<p><strong>a</strong></p>\n", HtmlContentWriter.Render(RichText.Strong "a"))

[<Fact>]
let ``A negative number in Hebrew keeps its invisible mark, and text from somebody else does not`` () =
    let options = ContentOptions(FormatProvider = CultureInfo.GetCultureInfo "he-IL")
    let name = "\u200Ea"
    Assert.Equal("\\u200Ea \u200E-1.5\n", TextContentWriter.Render(options.Format($"{name} {-1.5:F1}"), options))

/// The name of the argument that an error is about.
let private argument (action: unit -> obj) =
    Assert.ThrowsAny<ArgumentException>(fun () -> action () |> ignore).ParamName

[<Fact>]
let ``An error names the argument that the caller wrote`` () =
    let refused = Uri "javascript:alert(1)"
    let missing = Unchecked.defaultof<string>

    Assert.Equal("Title", argument (fun () -> HtmlPage " "))
    Assert.Equal("value", argument (fun () -> HtmlPage("a", Language = "")))
    Assert.Equal("Directory", argument (fun () -> ImageFolder("", "images")))
    Assert.Equal("LinkPath", argument (fun () -> ImageFolder("images", missing)))
    Assert.Equal("Text", argument (fun () -> TextRun missing))
    Assert.Equal("Target", argument (fun () -> TextRun("a", Target = refused)))
    Assert.Equal("text", argument (fun () -> RichText.Strong missing))
    Assert.Equal("target", argument (fun () -> RichText.Link("a", refused)))
    Assert.Equal("tex", argument (fun () -> RichText.Equation missing))
    Assert.Equal("tex", argument (fun () -> EquationBlock " "))

    let table = TableBlock([ TableHeading "a" ], [])
    Assert.Equal("text", argument (fun () -> ContentOptions.Default.Format $"The data: {table}"))

[<Fact>]
let ``Another number is not a style or an alignment`` () =
    for number in [ -1; 4 ] do
        Assert.Equal("Style", argument (fun () -> TextRun("a", enum<RunStyle> number)))

    for number in [ -1; 2 ] do
        let alignment = enum<CellAlignment> number
        Assert.Equal("Alignment", argument (fun () -> TableHeading("a", alignment)))
        Assert.Equal(
            "value",
            argument (fun () -> ContentColumn<int>("a", (fun value -> box value), Alignment = alignment))
        )

    Assert.Equal(Nullable(), ContentColumn<int>("a", (fun value -> box value), Alignment = Nullable()).Alignment)
