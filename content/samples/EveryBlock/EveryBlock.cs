#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Content/Axiotypic.Content.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

using var page = new ConsoleContentWriter(Console.Out);

page.WriteHeading(1, "Dose study");
page.WriteLine($"Text can be {RichText.Strong("strong")}, {RichText.Emphasis("stressed")} or {RichText.Code("code")}.");
page.WriteLine($"It can have a {RichText.Link("link", new Uri("https://example.com/"))}, and the mean is {12.345:F2}.");
page.WriteLine();
page.WriteLine("This paragraph is longer than most terminals are wide. Its lines break between words, so change the size of the window and run the sample again.");

page.WriteHeading(2, "Lists");
page.WriteBlock(new ListBlock(ListKind.Bulleted, "A short item.", "An item that is long enough to need a second line on a narrow terminal, which starts below the text of the first."));
page.WriteBlock(new ListBlock(ListKind.Numbered, "Measure.", "Compare."));

page.WriteHeading(2, "Tables");
(string Site, double Mean, string Note)[] sites =
[
    ("Leeds", 12.3456789, "The first site."),
    ("東京 (Tokyo)", 9.5, "Each of these characters takes two columns."),
    ("Llanfairpwllgwyngyllgogerychwyrndrobwllllantysiliogogogoch", 10.25, "A long word breaks only if the column is too narrow for it."),
];
var table = TableBlock.Create(
    page.Options,
    sites,
    new("Site", site => site.Site),
    new("Mean", site => site.Mean),
    new("Note", site => site.Note));
page.WriteBlock(new TableBlock(table) { Title = "A table that wraps", Notes = ["Every column stays."] });

// A real table would come from a data frame. The mark lets a terminal leave out columns, and the 1,000 rows are not here.
var days = Enumerable.Range(1, 40);
page.WriteBlock(new TableBlock(
    days.Select(day => new TableHeading(page.Options.Text($"Day {day}"), CellAlignment.End)),
    Enumerable.Range(1, 2).Select(row => days.Select(day => page.Options.Text($"{row * day}"))))
{
    Title = "A table that can lose columns",
    CanDropColumns = true,
    OmittedRows = new OmittedRows(1, 1000),
});

page.WriteHeading(2, "Other blocks");
page.WriteBlock(new CodeBlock("if dose > 10:\n\tprint('high')", "python"));
page.WriteBlock(new EquationBlock(@"\text{response}_i = \beta_0 + \beta_1 \text{dose}_i + \varepsilon_i"));
page.WriteLine($"The slope is {RichText.Equation(@"\beta_1")}.");
page.WriteBlock(new CalloutBlock(CalloutKind.Note, "A value cannot act on the terminal: \e[31mthis is not red."));
page.WriteBlock(new CalloutBlock(CalloutKind.Warning, "The sample is small."));
page.WriteBlock(new ImageBlock("The response rises with the dose.", ImageSource.Svg(WriteFigure))
{
    Title = "Response by dose",
    Data = RichContent.Create(new TableBlock([new("Dose", CellAlignment.End), new("Response", CellAlignment.End)], [["5", "5"], ["95", "45"]])),
});
page.WriteBlock(new RawBlock("text/html", "<hr>", RichContent.Create(new ParagraphBlock("This text stands in for markup that only a web page can show."))));

static void WriteFigure(Stream output)
{
    using var text = new StreamWriter(output, leaveOpen: true);
    text.Write("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 50"><path d="M5 45 95 5" stroke="black"/></svg>""");
}
