# CommandLine release notes

## Next release

### Confirmation before an action

`Confirmation.AskAsync` asks a yes or no question on standard error. Add an option such as `--yes` for scripts.
The [guide](src/Axiotypic.CommandLine/README.md#ask-before-an-action) explains when the command can proceed without it.

### Progress on standard error

Use [`ProgressDisplay`](src/Axiotypic.CommandLine/README.md#show-progress) to show counts and elapsed time while
a command runs. The display reads counts on a separate thread. Redirected standard error gets occasional plain
lines unless you turn them off. The command's result still goes to standard output.

### Suggestions after a typing error

When a command or option is misspelled, the runner now writes any suggestions from System.CommandLine to standard
error after the errors. A script that compares diagnostics can see these extra lines. The exit code stays the same.

### Cancellation notice

Scripts that compare standard error can see an extra line when an asynchronous action takes more than a second to
stop. With the default limit it says `Canceling. Waiting up to 15 seconds for the command to stop.` The limit, the
last message and the exit code stay the same. See [how a run ends](src/Axiotypic.CommandLine/README.md#how-a-run-ends).

### Breaking change to command results

Rebuild tools that used `ResultWriter<T>.Text` or `.Table`. Set `Content` to a function that takes the result and
its formatting options and returns `RichContent`. It supplies `text`, `markdown` and `html`. Keep `Json` if your
tool writes JSON. Its settings and output stay the same.

Change `--output table` to `--output text` and `OutputFormat.Table` to `OutputFormat.Text`. A table is now part of a
result. If your tool offers both a table and sentences, choose the content in the command. For example, the
[file list](src/Axiotypic.CommandLine/README.md#write-a-result) uses a table by default and offers `--sentences`.

### Write lines and tables

Import `Axiotypic.Content` alongside `Axiotypic.CommandLine`. These examples use the guide's `FileCount` type.
Replace each `LineWriter.WriteLine` call with a line from `options.Text` in C# or `options.Format` in F#.
Use `TableBlock.Create` and `ContentColumn<TRow>` in place of `Table<TRow>` and `TableColumn<TRow>`.

```csharp
var sentences = new ResultWriter<FileCount[]>
{
    Content = (counts, options) => ResultContent.Lines(
        counts.Select(count => options.Text($"{count.File} has {count.Lines} lines"))),
};
var table = new ResultWriter<FileCount[]>
{
    Content = (counts, options) => RichContent.Create(
        TableBlock.Create(options, counts, new("File", count => count.File), new("Lines", count => count.Lines))),
};
```

```fsharp
let sentences =
    ResultWriter<FileCount[]>(
        Content =
            (fun counts options ->
                counts
                |> Seq.map (fun count -> options.Format $"{count.File} has {count.Lines} lines")
                |> ResultContent.Lines)
    )

let table =
    ResultWriter<FileCount[]>(
        Content =
            (fun counts options ->
                TableBlock.Create(
                    options,
                    counts,
                    ContentColumn<_>("File", fun count -> box count.File),
                    ContentColumn<_>("Lines", fun count -> box count.Lines)
                )
                |> fun block -> RichContent.Create(block))
    )
```

Keep file names and other values inside the interpolation. A line break in a name then prints as `\n` in text.
Paragraphs escape literal tabs too. Use a `CodeBlock` for preformatted text or columns to line up values.

### Update a custom table writer

`TableWriter` takes a `TableBlock` and a `TextWriter` for each table in text output. Write complete lines to that
buffer and leave it open. CommandLine discards the whole result on cancellation or a formatting error. Markdown
and HTML use the original blocks. See the [Spectre.Console example](src/Axiotypic.CommandLine/README.md#tables).

- Read `column.Text` in place of `column.Heading`. Cells, headings, titles and notes are `RichText`. Call
  `ToString()` for the display text. The callback receives escaped values in the output encoding.
- Use `EmptyText` in place of `EmptyMessage`. Set `CellAlignment.Start` or `CellAlignment.End` in place of
  `TableAlignment.Left` or `TableAlignment.Right`. Numeric columns align to the end by default.
- Build the table inside `Content`. It formats the rows at creation. The built-in layout wraps titles, empty
  messages and notes at the table width. `TableWidth` still sets that width for text output.

### SQL status

`axiotypic-sql status` still shows the five latest releases and steps and counts any earlier entries.
The text preview can wrap at the terminal width. Redirected text keeps the same lines and indentation.
Markdown, HTML and JSON still include both full journals.
