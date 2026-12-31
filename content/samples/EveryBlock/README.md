# Write every kind of block to a terminal

Both versions write a heading, text, lists, tables, code, an equation, a note, a warning, an image and markup with
`ConsoleContentWriter`.

## Run the sample

From the repository root, run [EveryBlock.cs](EveryBlock.cs) or [EveryBlock.fsx](EveryBlock.fsx) with the .NET SDK.
Both commands build the local library as needed.

```shell
dotnet run --file content/samples/EveryBlock/EveryBlock.cs -c Release
dotnet fsi content/samples/EveryBlock/EveryBlock.fsx
```

On macOS and Linux, you can also run `./content/samples/EveryBlock/EveryBlock.cs` or
`./content/samples/EveryBlock/EveryBlock.fsx` directly.

## What to look for

- **At a terminal.** If the terminal supports styles, headings are bold and stressed text is underlined. Long lines wrap,
  except for the saved path. Narrow the window and run the sample again to see the second table leave out middle columns.
- **In a file.** Add `> output.txt` to the command. The file has no escape sequences, no line wraps, and the second table
  has all 40 columns.
- **In both.** The note holds an escape sequence for red text. It shows as `\u001B[31m`, and the text is not red.
- **The equation.** A terminal shows it as text, such as `beta[1]` for the slope. `MarkdownContentWriter` and
  `HtmlContentWriter` give an equation that a page can draw.
- **The image.** A terminal cannot show it, so the sample saves a web page and shows its path. Open the page in a browser
  to see the image, its description and the two points behind it. In Visual Studio Code, the link shows the HTML source
  instead, so choose **Open in Integrated Browser** there. The file stays until you delete it. In a file, the image is
  only its title and description, and the sample saves no page.
