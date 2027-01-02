#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.Collections.Immutable
open System.IO
open Axiotypic.Content

let writeFigure (output: Stream) =
    use text = new StreamWriter(output, leaveOpen = true)

    text.Write
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 50"><path d="M5 45 95 5" stroke="black"/></svg>"""

do
    use page = new ConsoleContentWriter(Console.Out)

    page.WriteHeading(1, "Dose study")
    let strong, stressed, code = RichText.Strong "strong", RichText.Emphasis "stressed", RichText.Code "code"
    let link = RichText.Link("link", Uri "https://example.com/")
    page.WriteLineFormat $"Text can be {strong}, {stressed} or {code}."
    page.WriteLineFormat $"It can have a {link}, and the mean is {12.345:F2}."
    page.WriteLine()

    page.WriteLine
        "This paragraph is longer than most terminals are wide. Its lines break between words, so change the size of the window and run the sample again."

    page.WriteHeading(2, "Lists")

    page.WriteBlock(
        ListBlock(
            ListKind.Bulleted,
            "A short item.",
            "An item that is long enough to need a second line on a narrow terminal, which starts below the text of the first."
        )
    )

    page.WriteBlock(ListBlock(ListKind.Numbered, "Measure.", "Compare."))

    page.WriteHeading(2, "Tables")

    let sites =
        [
            "Leeds", 12.3456789, "The first site."
            "東京 (Tokyo)", 9.5, "Each of these characters takes two columns."
            "Llanfairpwllgwyngyllgogerychwyrndrobwllllantysiliogogogoch",
            10.25,
            "A long word breaks only if the column is too narrow for it."
        ]

    let table =
        TableBlock.Create(
            page.Options,
            sites,
            ContentColumn("Site", (fun (site, _, _) -> box site)),
            ContentColumn("Mean", (fun (_, mean, _) -> box mean)),
            ContentColumn("Note", (fun (_, _, note) -> box note))
        )

    let notes = ImmutableArray.Create(RichText.FromString "Every column stays.")
    page.WriteBlock(TableBlock(table, Title = "A table that wraps", Notes = notes))

    // A real table would come from a data frame. The mark lets a terminal leave out columns, and the 1,000 rows are not here.
    page.WriteBlock(
        TableBlock(
            [ for day in 1..40 -> TableHeading($"Day {day}", CellAlignment.End) ],
            [ for row in 1..2 -> seq { for day in 1..40 -> RichText.FromString $"{row * day}" } ],
            Title = "A table that can lose columns",
            CanDropColumns = true,
            OmittedRows = OmittedRows(1, 1000)
        )
    )

    page.WriteHeading(2, "Other blocks")
    page.WriteBlock(CodeBlock("if dose > 10:\n\tprint('high')", "python"))
    page.WriteBlock(EquationBlock @"\text{response}_i = \beta_0 + \beta_1 \text{dose}_i + \varepsilon_i")
    let slope = RichText.Equation @"\beta_1"
    page.WriteLineFormat $"The slope is {slope}."
    page.WriteBlock(CalloutBlock(CalloutKind.Note, "A value cannot act on the terminal: \027[31mthis is not red."))
    page.WriteBlock(CalloutBlock(CalloutKind.Warning, "The sample is small."))

    let data =
        TableBlock(
            [ TableHeading("Dose", CellAlignment.End); TableHeading("Response", CellAlignment.End) ],
            [
                [ RichText.FromString "5"; RichText.FromString "5" ]
                [ RichText.FromString "95"; RichText.FromString "45" ]
            ]
        )

    page.WriteBlock(
        ImageBlock(
            "The response rises with the dose.",
            ImageSource.Svg writeFigure,
            Title = "Response by dose",
            Data = RichContent.Create data
        )
    )

    page.WriteBlock(
        RawBlock(
            "text/html",
            "<hr>",
            RichContent.Create(ParagraphBlock "This text stands in for markup that only a web page can show.")
        )
    )
