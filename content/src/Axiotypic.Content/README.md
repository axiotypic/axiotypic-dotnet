# Axiotypic.Content

Let a value describe itself once, as headings, text, tables and images. A writer then turns the description into plain
text, text for a terminal, Markdown or HTML. The package targets .NET 11, depends on no other package, and works with
trimming and Native AOT. In the browser, use the plain text, Markdown or HTML writer.

This program writes Markdown:

```csharp
using Axiotypic.Content;

using var page = new MarkdownContentWriter(Console.Out);
page.WriteHeading(1, "Dose study");
page.WriteLine($"The mean response is {24.8167:F1}.");
page.WriteBlock(new ListBlock(ListKind.Bulleted, "North: 12 patients", "South: 9 patients"));
```

```fsharp
open System
open Axiotypic.Content

do
    use page = new MarkdownContentWriter(Console.Out)
    page.WriteHeading(1, "Dose study")
    page.WriteLineFormat $"The mean response is {24.8167:F1}."
    page.WriteBlock(ListBlock(ListKind.Bulleted, "North: 12 patients", "South: 9 patients"))
```

```markdown
# Dose study

The mean response is 24.8.

- North: 12 patients
- South: 9 patients
```

For the same report in another format, use `TextContentWriter`, `ConsoleContentWriter` or `HtmlContentWriter`.

The [guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md) has more examples in both
languages. It shows how to:

- [print a data frame](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#print-a-data-frame)
- [save a page to a file](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#save-a-page-to-a-file),
  so that an error never leaves half of one
- [wait for data while you save](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#wait-for-data-while-you-save),
  because `Save` must not get an `async` lambda
- [save images beside a Markdown file](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#save-images-beside-a-markdown-file)
- [write a document for Quarto](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#write-a-document-for-quarto)
  and [write figures as PNG images](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#write-figures-as-png-images)
- [open a figure from a terminal](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#open-a-figure-from-a-terminal),
  where its file is saved and how to turn that off
- [show a report while the program runs](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#show-a-report-while-the-program-runs),
  then save its sections in the order that suits a reader
- [write an equation](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#write-an-equation) once for
  every format
- [describe your own type](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#describe-your-own-type)
  or [one that you do not own](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#describe-a-type-that-you-do-not-own)
- [show a result while you explore](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#show-a-result-while-you-explore),
  in a terminal, [F# Interactive](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#show-content-in-f-interactive)
  or a notebook that takes HTML
- [choose when a value becomes text](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#choose-when-a-value-becomes-text),
  so that you can still change its culture or its rows

**No writer escapes the markup in a `RawBlock`.** Read
[how to write values that somebody else gave you](https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/Guide.md#write-values-that-somebody-else-gave-you)
before you use one.
